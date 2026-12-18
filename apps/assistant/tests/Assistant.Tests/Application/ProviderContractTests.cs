using System.Text.Json.Nodes;
using Assistant.Application.Intelligence;
using Assistant.Application.Ports;
using Assistant.Application.Tools;
using Assistant.Contracts;
using Assistant.Domain.Budget;
using Assistant.Domain.Reliability;
using Housing.Contracts.V1;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class ProviderContractTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Handle_DifferentProviders_SameVerifiedProjection(bool swapModel, bool swapTools)
    {
        ReadScenario s = new ReadScenario();
        AlternateGateway model = new AlternateGateway();
        AlternateProvider tools = new AlternateProvider();
        OutgoingMessage reply = await s.Create(swapModel ? model : s, swapTools ? tools : s)
            .HandleAsync(s.Text(), s.Request, CancellationToken.None);
        Assert.Equal(SampleInvoice, Assert.IsType<OutgoingMessage.Data<Invoice>>(reply).Value);
        Assert.Equal(1, s.Invocations + tools.Calls);
        Assert.Equal(1, s.Prompts.Count + model.Calls);
        Assert.Single(s.Charges);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 10000)]
    [InlineData(true, 10000)]
    public async Task Handle_InvalidInvoiceYear_BothProvidersRejectOnce(bool text, int year)
    {
        ReadScenario typed = new ReadScenario();
        typed.Respond = attempt => new ToolResult.Data<Invoice>(Schema, typed.Access.ServiceOwnerId,
            attempt.Id, SampleInvoice with { Year = year });
        ReadScenario wire = new ReadScenario();
        JsonObject invoice = JsonNode.Parse(SampleInvoice.ToJson())!.AsObject();
        invoice["year"] = year;
        InvoiceToolProvider provider = new InvoiceToolProvider(wire) { Reply = InvoiceToolProvider.Success(invoice.ToJsonString()) };

        OutgoingMessage expected = new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidResponse);
        Assert.Equal(expected, await wire.Create(provider: provider).HandleAsync(
            text ? wire.Text() : wire.Command(), wire.Request, CancellationToken.None));
        Assert.Single(provider.Calls);
        Assert.Equal(0, wire.Invocations);
        Assert.Equal(expected, await typed.RunAsync(text ? typed.Text() : typed.Command()));
        Assert.Equal(1, typed.Invocations);
        Assert.Equal(text ? 1 : 0, typed.Prompts.Count);
        Assert.Equal(typed.Prompts.Count, wire.Prompts.Count);
    }

    [Fact]
    public async Task Handle_SubstitutesCannotBypassDenial()
    {
        ReadScenario s = new ReadScenario { Denied = true };
        AlternateGateway model = new AlternateGateway();
        AlternateProvider tools = new AlternateProvider();
        OutgoingMessage reply = await s.Create(model, tools).HandleAsync(s.Text(), s.Request, CancellationToken.None);
        Assert.IsType<OutgoingMessage.Failed>(reply);
        Assert.Equal(0, model.Calls);
        Assert.Equal(0, tools.Calls);
    }

    private sealed class AlternateGateway : IModelGateway
    {
        public int Calls { get; private set; }

        public Task<ModelResult> GenerateAsync(AgentContext context, ResourceUsage limit, CancellationToken cancellationToken)
        {
            Calls++;
            AgentContext.Tool tool = context.Tools.Single();
            ToolCall proposal = new ToolCall(tool.Operation, tool.Version, SampleInvoice.Number);
            return Task.FromResult(new ModelResult(new AgentReply.Propose(proposal), Usage));
        }
    }

    private sealed class AlternateProvider : IToolProvider
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<ToolDefinition.Schema>> ListAsync(string service, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ToolDefinition.Schema>>([Schema with { Service = service }]);

        public Task<ToolResult> InvokeAsync(ToolDefinition.Schema expected, ToolCall proposal, Guid serviceOwnerId,
            Attempt attempt, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<ToolResult>(new ToolResult.Data<Invoice>(expected, serviceOwnerId,
                attempt.Id, SampleInvoice with { Number = proposal.Key }));
        }
    }
}
