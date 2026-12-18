using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class RecoveryTests
{
    [Theory]
    [InlineData(true, ExecutionStatus.Succeeded)]
    [InlineData(false, ExecutionStatus.Failed)]
    public void Reconcile_UncertainWrite_NoReplayBeforeOrAfterResolution(bool verified, ExecutionStatus expected)
    {
        ExecutionStep step = Step(Write);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        Guid id = s.Work.RequestApproval(action, s.Scope, Now, s.Work.Deadline);
        s.Work.Approve(id, action, s.Scope, Now);
        Attempt sent = s.Work.Start(action, s.Scope, default, Now);

        s.Work.Finish(sent, AttemptOutcome.Uncertain, Now);
        Assert.Equal(ExecutionStatus.NeedsReconciliation, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action, s.Scope, default, Now));
        Expect(AssistantError.AttemptMismatch, () => s.Work.Finish(sent, AttemptOutcome.Succeeded, Now));
        s.Work.Reconcile(sent, verified, s.Work.Deadline.AddHours(1));

        Assert.Equal(expected, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action, s.Scope, default, Now));
        Expect(AssistantError.AttemptMismatch, () => s.Work.Reconcile(sent, !verified, Now));
        Assert.Equal(expected, s.Work.Status);
    }

    [Fact]
    public void Finish_Retry_StableOperationNewAttemptAndBoundedRetries()
    {
        ExecutionStep step = Step(Read);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        DateTimeOffset due = Now.AddSeconds(5);
        Attempt first = s.Work.Start(action, s.Scope, default, Now);

        Expect(AssistantError.InvalidTransition, () => s.Work.Finish(first, AttemptOutcome.SafeToRetry, Now));
        s.Work.Finish(first, AttemptOutcome.SafeToRetry, Now, due);
        Assert.Equal(ExecutionStatus.WaitingRetry, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action, s.Scope, default, due.AddTicks(-1)));
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action with { Destination = "changed" }, s.Scope, default, due));
        Attempt second = s.Work.Start(action, s.Scope, default, due);

        Assert.Equal(first.Operation, second.Operation);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, second.Number);
        Expect(AssistantError.AttemptMismatch, () => s.Work.Finish(first, AttemptOutcome.Succeeded, due));
        s.Work.Finish(second, AttemptOutcome.SafeToRetry, due, due.AddSeconds(1));
        Assert.Equal(ExecutionStatus.Failed, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action, s.Scope, default, due.AddMinutes(1)));
    }

    [Fact]
    public void Start_ConfirmedActionAfterKnownNonExecution_RequiresNewApproval()
    {
        ExecutionStep step = Step(Send);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        Guid first = s.Work.RequestApproval(action, s.Scope, Now, s.Work.Deadline);
        s.Work.Approve(first, action, s.Scope, Now);
        Attempt sent = s.Work.Start(action, s.Scope, default, Now);
        s.Work.Finish(sent, AttemptOutcome.SafeToRetry, Now, Now);

        Expect(AssistantError.InvalidApproval, () => s.Work.Start(action, s.Scope, default, Now));
        Guid second = s.Work.RequestApproval(action, s.Scope, Now, s.Work.Deadline);
        Expect(AssistantError.InvalidApproval, () => s.Work.Approve(first, action, s.Scope, Now));
        s.Work.Approve(second, action, s.Scope, Now);

        Assert.Equal(sent.Operation, s.Work.Start(action, s.Scope, default, Now).Operation);
    }

    [Fact]
    public void Cancel_ActiveAndPendingWork_PreservesKnownEffectsAndResolvesUncertainty()
    {
        ExecutionStep a = Step(Read);
        ExecutionStep b = Step(Read);
        ExecutionStep c = Step(Read);
        Scenario s = new Scenario(a, b, c);
        Attempt done = s.Work.Start(s.Bind(a), s.Scope, default, Now);
        s.Work.Finish(done, AttemptOutcome.Succeeded, Now);
        Attempt running = s.Work.Start(s.Bind(b), s.Scope, default, Now);

        s.Work.Cancel();
        Assert.Equal(ExecutionStatus.CancelRequested, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(s.Bind(c), s.Scope, default, Now));
        s.Work.Finish(running, AttemptOutcome.Uncertain, Now);
        Assert.Equal(ExecutionStatus.NeedsReconciliation, s.Work.Status);
        s.Work.Reconcile(running, false, Now);

        Assert.Equal(ExecutionStatus.PartiallyCompleted, s.Work.Status);
        Assert.Equal(StepStatus.Succeeded, s.Work.Inspect(a.Id).Status);
        Assert.Equal(StepStatus.Failed, s.Work.Inspect(b.Id).Status);
        Assert.Equal(StepStatus.Cancelled, s.Work.Inspect(c.Id).Status);
    }

    [Fact]
    public void Finish_FailedPrerequisite_NeverRunsDependent()
    {
        ExecutionStep query = Step(Read);
        ExecutionStep next = Step(Read, query.Id);
        Scenario s = new Scenario(query, next);
        Attempt attempt = s.Work.Start(s.Bind(query), s.Scope, default, Now);

        s.Work.Finish(attempt, AttemptOutcome.Failed, Now);

        Assert.Equal(ExecutionStatus.Failed, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(s.Bind(next), s.Scope, default, Now));
    }
}
