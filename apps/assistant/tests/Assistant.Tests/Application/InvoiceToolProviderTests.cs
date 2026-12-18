using System.Text.Json;
using Assistant.Application.Intelligence;
using Assistant.Application.Ports;
using Assistant.Contracts;
using Assistant.Domain.Reliability;
using Assistant.Telegram;
using Housing.Contracts.V1;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using static Assistant.Tests.Application.InvoiceToolProvider;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class InvoiceToolProviderTests
{
    private static Task<OutgoingMessage> RunAsync(ReadScenario scenario, InvoiceToolProvider provider, bool text) =>
        scenario.Create(provider: provider).HandleAsync(text ? scenario.Text() : scenario.Command(), scenario.Request, CancellationToken.None);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Handle_ApprovedRead_SendsOnlyNumberAndReturnsSameTypedResult(bool text)
    {
        ReadScenario scenario = new ReadScenario { Funded = text };
        InvoiceToolProvider provider = new InvoiceToolProvider(scenario);
        OutgoingMessage result = await RunAsync(scenario, provider, text);
        Assert.Equal(SampleInvoice, Assert.IsType<OutgoingMessage.Data<Invoice>>(result).Value);
        JsonElement call = JsonElement.Parse(Assert.Single(provider.Calls));
        Assert.Equal(Read.Operation, call.GetProperty("name").GetString());
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(InvoiceContractTests.Samples("requests.jsonl")[0]),
            call.GetProperty("arguments")));
        Assert.Equal(text ? 1 : 0, scenario.Prompts.Count);
        Assert.Equal(text ? 1 : 0, scenario.Reservations);
        if (text)
        {
            Assert.Equal(new AgentContext.Tool(Read.Operation, Read.Version, Schema.InputSchema),
                Assert.Single(Assert.Single(scenario.Prompts).Tools));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Handle_InvalidListingOrAccess_NoCallOrPrompt(bool text)
    {
        string input = Schema.InputSchema;
        string output = Schema.OutputSchema;
        Action<InvoiceToolProvider>[] changes =
        [
            provider => provider.Service = "other",
            provider => provider.Version++,
            provider => provider.Listing = ListResult(input, output, duplicate: true),
            provider => provider.Listing = ListResult(input.Replace("false", "true", StringComparison.Ordinal), output),
            provider => provider.Listing = ListResult(input, output.Replace("Voided", "Draft", StringComparison.Ordinal)),
            provider => provider.Listing = ListResult(input, output.Replace("fixed-point", "floating", StringComparison.Ordinal)),
            provider => provider.Listing = ListResult("{\"title\":\"extra\"," + input[1..], output),
            provider => provider.Listing = ListResult(input, output.Replace("#/$defs/amount", "urn:external", StringComparison.Ordinal)),
        ];
        foreach (Action<InvoiceToolProvider> change in changes)
        {
            ReadScenario scenario = new ReadScenario();
            InvoiceToolProvider provider = new InvoiceToolProvider(scenario);
            change(provider);
            Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied), await RunAsync(scenario, provider, text));
            Assert.Empty(provider.Calls);
            Assert.Empty(scenario.Prompts);
        }

        ReadScenario denied = new ReadScenario { Denied = true };
        InvoiceToolProvider substitute = new InvoiceToolProvider(denied);
        Assert.Equal(await denied.RunAsync(text ? denied.Text() : denied.Command()), await RunAsync(denied, substitute, text));
        Assert.Empty(substitute.Calls);
        Assert.Empty(denied.Prompts);
        Assert.Equal(0, denied.Invocations);
    }

    [Fact]
    public async Task List_ReorderedSchemas_StillRequiresCurrentContractAtInvocation()
    {
        ReadScenario scenario = new ReadScenario();
        InvoiceToolProvider provider = new InvoiceToolProvider(scenario)
        {
            Listing = ListResult(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "v1", "get-invoice-request.schema.json")),
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "v1", "invoice.schema.json"))),
        };
        Assert.IsType<OutgoingMessage.Data<Invoice>>(await RunAsync(scenario, provider, true));
        Assert.Single(provider.Calls);
        provider.Version++;
        Attempt attempt = new Attempt(Guid.CreateVersion7(), new OperationId(scenario.Request.TaskId, Guid.CreateVersion7()), 1, scenario.Now);
        Assert.IsType<Assistant.Application.Tools.ToolResult.Failure>(await provider.InvokeAsync(Schema, Lookup,
            scenario.Access.ServiceOwnerId, attempt, CancellationToken.None));
        Assert.Single(provider.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Handle_MalformedOrForgedSuccess_FailsOnceWithoutDisclosure(bool text)
    {
        string valid = SampleInvoice.ToJson();
        string[] replies =
        [
            .. InvoiceContractTests.Samples("rejected-invoices.txt").Select(Success),
            Success((SampleInvoice with { Number = "INV-999" }).ToJson()),
            Success("null"),
            Success("[]"),
            Success(valid).Replace("false", "true", StringComparison.Ordinal),
            JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = valid } } }),
            "{\"isError\":true,\"isError\":false,\"structuredContent\":" + valid + "}",
            "{",
        ];
        foreach (string reply in replies)
        {
            ReadScenario scenario = new ReadScenario();
            InvoiceToolProvider provider = new InvoiceToolProvider(scenario) { Reply = reply };
            Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidResponse), await RunAsync(scenario, provider, text));
            Assert.Single(provider.Calls);
            Assert.Equal(text ? 1 : 0, scenario.Prompts.Count);
            Assert.Equal(0, scenario.Invocations);
        }
    }

    [Fact]
    public async Task Read_PrivateAndSharedPaths_EqualValuesAndDisplay()
    {
        ReadScenario scenario = new ReadScenario();
        InvoiceToolProvider provider = new InvoiceToolProvider(scenario) { Reply = Success(InvoiceContractTests.Samples("invoices.jsonl")[1]) };
        OutgoingMessage reply = await scenario.Create(provider: provider).HandleAsync(
            scenario.Command() with { Key = RecordingCallInvoker.Number }, scenario.Request, CancellationToken.None);
        Invoice invoice = Assert.IsType<OutgoingMessage.Data<Invoice>>(reply).Value;
        Assert.Single(provider.Calls);

        RecordingCallInvoker housing = new RecordingCallInvoker();
        GrpcInvoiceReader legacy = new GrpcInvoiceReader(housing);
        InvoiceAccess access = new InvoiceAccess(scenario.Access.ServiceOwnerId, true);
        InvoiceResult result = await legacy.GetAsync(access.HousingOwnerId, invoice.Number, CancellationToken.None);
        Assert.Equal(invoice, Assert.IsType<InvoiceResult.Found>(result).Invoice);
        Assert.Equal(access.HousingOwnerId.ToString("D"), Assert.Single(Assert.Single(housing.Calls).Options.Headers!).Value);
        Assert.Equal(await DisplayAsync(legacy, access), await DisplayAsync(new VerifiedReader(invoice), access));
    }

    private static async Task<string> DisplayAsync(IInvoiceReader reader, InvoiceAccess access)
    {
        const long Owner = 101;
        InvoiceCommand command = new InvoiceCommand(Owner, access, new ReadInvoice(reader));
        Message message = new Message
        {
            Chat = new Chat { Id = Owner, Type = ChatType.Private },
            From = new User { Id = Owner, FirstName = "Owner" },
            Text = "/invoice " + RecordingCallInvoker.Number,
        };
        InvoiceReply? reply = await command.HandleAsync(new Update { Message = message }, CancellationToken.None);
        return Assert.IsType<InvoiceReply>(reply).Text;
    }

    private sealed class VerifiedReader(Invoice invoice) : IInvoiceReader
    {
        public Task<InvoiceResult> GetAsync(Guid ownerId, string number, CancellationToken cancellationToken) =>
            Task.FromResult<InvoiceResult>(new InvoiceResult.Found(invoice));
    }
}
