using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ExecutionTaskTests
{
    [Fact]
    public void Inspect_DuplicateAfterSuccess_ReturnsOriginalReceiptAndNoNewDispatch()
    {
        ExecutionStep step = Step(Read);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        Attempt sent = s.Work.Start(action, s.Scope, Capacity, Now);
        s.Work.Finish(sent, AttemptOutcome.Succeeded, Now);

        StepSnapshot receipt = s.Work.Inspect(step.Id);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action, s.Scope, default, Now));

        Assert.Equal(new StepSnapshot(sent.Operation, StepStatus.Succeeded, sent, null), receipt);
        Assert.Equal(receipt, s.Work.Inspect(step.Id));
        Assert.Equal(ExecutionStatus.Succeeded, s.Work.Status);
    }

    [Fact]
    public void Finish_FailedParallelStep_StopsWaitingStepsAndStillAcceptsVerifiedResults()
    {
        ExecutionStep first = Step(Read);
        ExecutionStep second = Step(Read);
        ExecutionStep waiting = Step(Write);
        Scenario s = new Scenario(first, second, waiting);
        s.Work.RequestApproval(s.Bind(waiting), s.Scope, Now, s.Work.Deadline);
        Attempt failed = s.Work.Start(s.Bind(first), s.Scope, default, Now);
        Attempt other = s.Work.Start(s.Bind(second), s.Scope, default, Now);

        s.Work.Finish(failed, AttemptOutcome.Failed, Now);
        Assert.Equal(StepStatus.Cancelled, s.Work.Inspect(waiting.Id).Status);
        Assert.Equal(ExecutionStatus.CancelRequested, s.Work.Status);
        s.Work.Finish(other, AttemptOutcome.Succeeded, Now);

        Assert.Equal(ExecutionStatus.PartiallyCompleted, s.Work.Status);
        Assert.Equal(StepStatus.Succeeded, s.Work.Inspect(second.Id).Status);
    }

    [Fact]
    public void AddChild_StepCap_DeniesFurtherExpansionWithoutChangingVersion()
    {
        ExecutionStep root = new ExecutionStep(Guid.CreateVersion7(), "analyze", ExecutionStrategy.BoundedAnalysis);
        Scenario s = new Scenario(root);
        Attempt parent = s.Work.Start(s.Bind(root), s.Scope, default, Now);
        for (int i = 1; i < s.Plan.Limits.MaxSteps; i++)
        {
            s.Work.AddChild(parent, Step(Read, root.Id), Now);
        }

        int before = s.Work.PlanVersion;
        Expect(AssistantError.AnalysisLimit, () => s.Work.AddChild(parent, Step(Read, root.Id), Now));

        Assert.Equal(before, s.Work.PlanVersion);
        Assert.Equal(ExecutionStatus.Running, s.Work.Status);
    }

    [Fact]
    public void Start_RetrievalWithRevokedRead_NoDispatch()
    {
        ExecutionStep retrieval = new ExecutionStep(Guid.CreateVersion7(), "read", ExecutionStrategy.Retrieval);
        Scenario s = new Scenario(retrieval);
        ActionScope revoked = new ActionScope(s.Scope.OwnerId, []);

        Expect(AssistantError.AccessDenied, () => s.Work.Start(s.Bind(retrieval), revoked, Capacity, Now));

        Assert.Equal(Capacity, s.Work.Available);
        Assert.Null(s.Work.Inspect(retrieval.Id).LatestAttempt);
    }

    [Fact]
    public void RequestApproval_ReadOnlyOperation_RejectsUnnecessaryApproval()
    {
        ExecutionStep step = Step(Read);
        Scenario s = new Scenario(step);

        Expect(AssistantError.InvalidApproval, () => s.Work.RequestApproval(s.Bind(step), s.Scope, Now, s.Work.Deadline));

        Assert.Equal(ExecutionStatus.Pending, s.Work.Status);
    }
}
