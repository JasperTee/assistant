using Assistant.Application.Intelligence;
using Assistant.Contracts;
using Assistant.Domain.Authorization;
using Assistant.Domain.Budget;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class ToolExecutorTests
{
    [Theory]
    [InlineData("owner")]
    [InlineData("grants")]
    [InlineData("revision")]
    [InlineData("context")]
    [InlineData("deadline")]
    public async Task Dispatch_RechecksTrustedInputsAfterPlanning(string change)
    {
        ReadScenario s = new ReadScenario();
        s.Infer = _ =>
        {
            switch (change)
            {
                case "owner":
                    s.Access = s.Access with { ServiceOwnerId = Guid.CreateVersion7() };
                    break;
                case "grants":
                    s.Access = s.Access with { Grants = new ActionScope(s.Request.Delivery.OwnerId, []) };
                    break;
                case "revision":
                    s.Access = s.Access with { RevisionId = Guid.CreateVersion7() };
                    break;
                case "context":
                    s.Revision = null;
                    break;
                case "deadline":
                    s.Now = s.Request.Deadline;
                    break;
            }

            return new ModelResult(new AgentReply.Propose(Lookup), Usage);
        };
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Single(s.Charges);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Dispatch_GrantRevokedDuringRead_HidesResult()
    {
        ReadScenario s = new ReadScenario();
        s.OnDispatch = () => s.Denied = true;
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied), await s.RunAsync(s.Command()));
        Assert.Equal(1, s.Invocations);
    }

    [Fact]
    public async Task Dispatch_ModelUsedFinalCall_NoServiceRequest()
    {
        ReadScenario s = new ReadScenario();
        s.Request = s.Request with { Capacity = new ResourceUsage(100, 1, 10) };
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await s.RunAsync(s.Text()));
        Assert.Single(s.Charges);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Dispatch_Timeout_NoReplayOrPrivateError()
    {
        ReadScenario s = new ReadScenario { OnDispatch = () => throw new TimeoutException("synthetic-detail") };
        OutgoingMessage response = await s.RunAsync(s.Command());
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.Unavailable), response);
        Assert.DoesNotContain("synthetic-detail", response.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, s.Invocations);
    }

    [Fact]
    public async Task Dispatch_PreCancelled_StopsImmediately()
    {
        ReadScenario s = new ReadScenario();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => s.RunAsync(s.Command(), new CancellationToken(true)));
        Assert.Equal(0, s.Invocations);
    }
}
