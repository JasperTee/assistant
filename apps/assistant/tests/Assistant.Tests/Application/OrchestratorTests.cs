using Assistant.Application.Intelligence;
using Assistant.Contracts;
using Assistant.Domain.Budget;
using Housing.Contracts.V1;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class OrchestratorTests
{
    [Fact]
    public async Task Command_NoModelAndNoModelGrants_UsesDirectRead()
    {
        ReadScenario s = new ReadScenario { Funded = false, Infer = _ => throw new TimeoutException() };
        s.Access = s.Access with { ModelAccess = new Domain.Context.DisclosurePolicy(s.Request.Delivery.OwnerId, []) };
        OutgoingMessage reply = await s.RunAsync(s.Command() with { Key = " INV-017 " });
        Assert.Equal(SampleInvoice, Assert.IsType<OutgoingMessage.Data<Invoice>>(reply).Value);
        Assert.Empty(s.Prompts);
        Assert.Empty(s.Audiences);
        Assert.Equal(0, s.Reservations);
        Assert.Equal(1, s.Invocations);
    }

    [Theory]
    [InlineData("Read an invoice")]
    [InlineData("Read INV-017 and INV-012")]
    [InlineData("Read INV-0179")]
    [InlineData("Read INV-090")]
    [InlineData("Read INV-017 or [INV-090]")]
    [InlineData("Read INV-017 and INV-090/INV-012")]
    public async Task Text_UnsupportedOrAmbiguousReference_AsksInsteadOfDispatching(string text)
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Clarification>(await s.RunAsync(s.Text(text)));
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Text_QuotedKey_IsAnExactReference()
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Data<Invoice>>(await s.RunAsync(s.Text("Read 'INV-017'.")));
        Assert.Equal(1, s.Invocations);
    }

    [Fact]
    public async Task Text_SpecialistHasSeparateContextAndSharesCapacity()
    {
        ReadScenario s = new ReadScenario
        {
            Infer = context => new ModelResult(context.Role == "supervisor"
            ? new AgentReply.Assignment("specialist") : new AgentReply.Propose(Lookup), Usage)
        };
        Assert.IsType<OutgoingMessage.Data<Invoice>>(await s.RunAsync(s.Text()));
        Assert.Equal([s.Audience("supervisor"), s.Audience("specialist")], s.Audiences);
        Assert.Equal(2, s.Charges.Count);
        Assert.Equal(1, s.Invocations);
    }

    [Fact]
    public async Task Text_InsufficientRemainingTokens_StopsBeforeSecondInference()
    {
        ReadScenario s = new ReadScenario { Infer = _ => new ModelResult(new AgentReply.Assignment("specialist"), Usage) };
        s.Request = s.Request with { Capacity = new ResourceUsage(139, 3, 20) };
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await s.RunAsync(s.Text()));
        Assert.Single(s.Prompts);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Command_ForeignConversationOrPrincipal_NeverDispatches()
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Command() with { ConversationId = Guid.CreateVersion7() }));
        s.Access = s.Access with { PrincipalId = Guid.CreateVersion7() };
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Empty(s.Prompts);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Command_MissingKeyRequestsClarification()
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Clarification>(await s.RunAsync(s.Command() with { Key = "" }));
        Assert.Equal(0, s.Invocations);
    }
}
