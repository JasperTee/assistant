using Assistant.Application.UseCases.Conversations;
using Assistant.Application.UseCases.Housing;
using Assistant.Contracts;
using Assistant.Domain.Context;
using Housing.Contracts.V1;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class UseCaseTests
{
    [Fact]
    public async Task Execute_DirectLookupWithoutConversationServices_ReadsOnce()
    {
        ReadScenario scenario = new ReadScenario { Funded = false };
        scenario.Access = scenario.Access with { ModelAccess = new DisclosurePolicy(scenario.Request.Delivery.OwnerId, []) };
        GetInvoice invoices = scenario.Invoices();
        GetInvoice.Query query = new GetInvoice.Query(Guid.CreateVersion7(), scenario.Request.ConversationId,
            scenario.Now, " INV-017 ");

        OutgoingMessage result = await invoices.ExecuteAsync(query, scenario.Request, CancellationToken.None);

        Assert.Equal(SampleInvoice, Assert.IsType<OutgoingMessage.Data<Invoice>>(result).Value);
        Assert.Equal(1, scenario.Invocations);
        Assert.Empty(scenario.Audiences);
        Assert.Empty(scenario.Prompts);
        Assert.Equal(0, scenario.Reservations);
        Assert.DoesNotContain(Lookup.Key, query.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Execute_SameLookupThroughBothUseCases_SameInvoiceAndSeparateCosts(bool offline)
    {
        ReadScenario scenario = new ReadScenario();
        InvoiceToolProvider? provider = offline ? new InvoiceToolProvider(scenario) : null;
        GetInvoice invoices = scenario.Invoices(provider);
        ProcessMessage conversations = scenario.Conversations(invoices);
        GetInvoice.Query query = new GetInvoice.Query(Guid.CreateVersion7(), scenario.Request.ConversationId,
            scenario.Now, Lookup.Key);

        OutgoingMessage direct = await invoices.ExecuteAsync(query, scenario.Request, CancellationToken.None);
        scenario.Request = scenario.Request with { TaskId = Guid.CreateVersion7() };
        OutgoingMessage text = await conversations.ExecuteAsync(scenario.Text(), scenario.Request, CancellationToken.None);

        Assert.Equal(SampleInvoice, Assert.IsType<OutgoingMessage.Data<Invoice>>(direct).Value);
        Assert.Equal(direct, text);
        Assert.Equal(2, provider?.Calls.Count ?? scenario.Invocations);
        Assert.Single(scenario.Prompts);
        Assert.Single(scenario.Charges);
    }

    [Theory]
    [InlineData("invoice.issue", 1)]
    [InlineData("invoice.get", 2)]
    public async Task Handle_UnknownCommand_NeverRedirectsToInvoiceOrModel(string operation, int version)
    {
        ReadScenario scenario = new ReadScenario();
        IncomingMessage.Command command = scenario.Command() with { Operation = operation, Version = version };

        OutgoingMessage result = await scenario.RunAsync(command);

        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied), result);
        Assert.Equal(0, scenario.Invocations);
        Assert.Empty(scenario.Prompts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Execute_InvalidEnvelopeDeadlineOrCancellation_StopsBothUseCases(bool text)
    {
        ReadScenario scenario = new ReadScenario();
        GetInvoice invoices = scenario.Invoices();
        ProcessMessage conversations = scenario.Conversations(invoices);
        GetInvoice.Query query = new GetInvoice.Query(Guid.CreateVersion7(), scenario.Request.ConversationId,
            scenario.Now, Lookup.Key);
        Task<OutgoingMessage> RunAsync(CancellationToken token = default) => text
            ? conversations.ExecuteAsync(scenario.Text(), scenario.Request, token)
            : invoices.ExecuteAsync(query, scenario.Request, token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(new CancellationToken(true)));
        scenario.Request = scenario.Request with { Deadline = scenario.Now };
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await RunAsync());
        scenario.Request = scenario.Request with { Deadline = scenario.Now.AddMinutes(1), PrincipalId = Guid.Empty };
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied), await RunAsync());
        Assert.Equal(0, scenario.Invocations);
        Assert.Empty(scenario.Audiences);
        Assert.Empty(scenario.Prompts);
    }

    [Fact]
    public async Task Execute_ConversationDeniedModelAccess_NeverFallsBackToCommand()
    {
        ReadScenario scenario = new ReadScenario();
        scenario.Access = scenario.Access with { ModelAccess = new DisclosurePolicy(scenario.Request.Delivery.OwnerId, []) };
        ProcessMessage conversations = scenario.Conversations(scenario.Invoices());

        OutgoingMessage result = await conversations.ExecuteAsync(scenario.Text(), scenario.Request, CancellationToken.None);

        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied), result);
        Assert.Empty(scenario.Prompts);
        Assert.Equal(0, scenario.Invocations);
    }
}
