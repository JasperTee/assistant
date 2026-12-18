using Assistant.Application.Intelligence;
using Assistant.Contracts;
using Assistant.Domain.Budget;
using Housing.Contracts.V1;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class AgentTests
{
    [Fact]
    public async Task Propose_SettlesVerifiedUsageOnce()
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Data<Invoice>>(await s.RunAsync(s.Text()));
        Assert.Equal(new ResourceUsage(40, 1, 4), Assert.Single(s.Charges).Value);
        Assert.Equal(1, s.Reservations);
        Assert.Equal(1, s.Invocations);
    }

    [Fact]
    public async Task Propose_NoAllowance_SendsNothing()
    {
        ReadScenario s = new ReadScenario { Funded = false };
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await s.RunAsync(s.Text()));
        Assert.Empty(s.Prompts);
        Assert.Empty(s.Charges);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Propose_CancellationDuringCall_HoldsUnknownUsage()
    {
        using CancellationTokenSource stop = new CancellationTokenSource();
        ReadScenario s = new ReadScenario
        {
            Infer = _ =>
            {
                stop.Cancel();
                stop.Token.ThrowIfCancellationRequested();
                throw new InvalidOperationException();
            },
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.RunAsync(s.Text(), stop.Token));
        Assert.Null(Assert.Single(s.Charges).Value);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Propose_RevokedBeforeGeneration_ReleasesUnusedReservation()
    {
        ReadScenario s = new ReadScenario();
        s.OnReserve = () => s.Denied = true;
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Equal(default(ResourceUsage), Assert.Single(s.Charges).Value);
        Assert.Empty(s.Prompts);
    }

    [Fact]
    public async Task Propose_OverreportedUsage_HoldsReservation()
    {
        ReadScenario s = new ReadScenario
        {
            Infer = _ => new ModelResult(new AgentReply.Propose(Lookup),
            Usage with { CachedTokens = 500 })
        };
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Null(Assert.Single(s.Charges).Value);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Propose_SpecialistCannotDelegateAgain()
    {
        ReadScenario s = new ReadScenario { Infer = _ => new ModelResult(new AgentReply.Assignment("specialist"), Usage) };
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Equal(2, s.Prompts.Count);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Propose_ContextReadReachedDeadline_DoesNotReserve()
    {
        ReadScenario s = new ReadScenario();
        s.OnRead = () => s.Now = s.Request.Deadline;
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await s.RunAsync(s.Text()));
        Assert.Equal(0, s.Reservations);
        Assert.Empty(s.Charges);
        Assert.Empty(s.Prompts);
        Assert.Equal(0, s.Invocations);
    }
}
