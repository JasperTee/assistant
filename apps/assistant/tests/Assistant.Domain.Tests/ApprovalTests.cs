using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ApprovalTests
{
    [Theory]
    [InlineData(RiskLevel.WriteSelf)]
    [InlineData(RiskLevel.External)]
    public void Start_SensitiveAction_RequiresOneExactApproval(RiskLevel risk)
    {
        ExecutionStep step = Step(risk == RiskLevel.External ? Send : Write);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        ExecutionTask work = s.Work;

        Expect(AssistantError.InvalidApproval, () => work.Start(action, s.Scope, default, Now));
        Guid id = work.RequestApproval(action, s.Scope, Now, Now.AddMinutes(1));
        Assert.Equal(ExecutionStatus.AwaitingApproval, work.Status);
        Expect(AssistantError.InvalidApproval, () => work.Start(action, s.Scope, default, Now));
        Expect(AssistantError.InvalidApproval, () => work.Approve(Guid.CreateVersion7(), action, s.Scope, Now));
        work.Approve(id, action, s.Scope, Now);
        Expect(AssistantError.InvalidApproval, () => work.Approve(id, action, s.Scope, Now));
        Assert.Equal(StepStatus.Approved, work.Inspect(step.Id).Status);

        Attempt attempt = work.Start(action, s.Scope, default, Now);
        Expect(AssistantError.InvalidTransition, () => work.Start(action, s.Scope, default, Now));
        work.Finish(attempt, AttemptOutcome.Succeeded, Now);
        Expect(AssistantError.InvalidTransition, () => work.Approve(id, action, s.Scope, Now));
        Assert.Equal(ExecutionStatus.Succeeded, work.Status);
    }

    [Fact]
    public void Start_ChangedBindingOrAuthority_RejectsWithoutSpending()
    {
        ExecutionStep step = Step(Write);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        Guid id = s.Work.RequestApproval(action, s.Scope, Now, Now.AddMinutes(5));
        s.Work.Approve(id, action, s.Scope, Now);

        ActionBinding[] changes =
        [
            action with { ArgumentsDigest = "changed" },
            action with { Destination = "other" },
            action with { RecordVersion = "2" },
        ];
        foreach (ActionBinding changed in changes)
        {
            Expect(AssistantError.InvalidApproval, () => s.Work.Start(changed, s.Scope, Capacity, Now));
        }

        ActionBinding[] substitutions =
        [
            action with { OwnerId = Guid.CreateVersion7() },
            action with { TaskId = Guid.CreateVersion7() },
            action with { PlanVersion = 2 },
            action with { Policy = Read },
            action with { Policy = Write with { Risk = RiskLevel.Read } },
            action with { ArgumentsDigest = " " },
        ];
        foreach (ActionBinding changed in substitutions)
        {
            Expect(AssistantError.AccessDenied, () => s.Work.Start(changed, s.Scope, Capacity, Now));
        }

        ActionScope[] revoked =
        [
            new ActionScope(Guid.CreateVersion7(), [Write]),
            new ActionScope(s.Scope.OwnerId, []),
            new ActionScope(s.Scope.OwnerId, [Write with { Version = 2 }]),
            new ActionScope(s.Scope.OwnerId, [Write with { Risk = RiskLevel.Forbidden }]),
        ];
        foreach (ActionScope scope in revoked)
        {
            Expect(AssistantError.AccessDenied, () => s.Work.Start(action, scope, Capacity, Now));
        }

        Assert.Equal(Capacity, s.Work.Available);
        Assert.Equal(StepStatus.Approved, s.Work.Inspect(step.Id).Status);
        Assert.DoesNotContain(action.ArgumentsDigest, action.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Approve_ExpiredReplacedAndRejected_CannotDispatch()
    {
        ExecutionStep step = Step(Write);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        DateTimeOffset expires = Now.AddMinutes(7);
        Expect(AssistantError.InvalidApproval, () => s.Work.RequestApproval(action, s.Scope, Now, Now));
        Expect(AssistantError.InvalidApproval, () => s.Work.RequestApproval(action, s.Scope, Now, s.Work.Deadline.AddTicks(1)));
        Guid id = s.Work.RequestApproval(action, s.Scope, Now, expires);

        Expect(AssistantError.InvalidApproval, () => s.Work.Approve(id, action, s.Scope, Now.AddTicks(-1)));
        Expect(AssistantError.InvalidApproval, () => s.Work.Approve(id, action, s.Scope, expires));
        Guid next = s.Work.RequestApproval(action, s.Scope, expires, s.Work.Deadline);
        Expect(AssistantError.InvalidApproval, () => s.Work.Approve(id, action, s.Scope, expires));
        s.Work.Reject(next, action, s.Scope, expires);

        Assert.Equal(ExecutionStatus.Cancelled, s.Work.Status);
        Expect(AssistantError.InvalidTransition, () => s.Work.Start(action, s.Scope, default, expires));
    }

    [Fact]
    public void Start_GrantedBeforeExpiry_StillRequiresTimeAndCapacity()
    {
        ExecutionStep step = Step(Write);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        DateTimeOffset expires = Now.AddMinutes(3);
        Guid id = s.Work.RequestApproval(action, s.Scope, Now, expires);
        s.Work.Approve(id, action, s.Scope, Now);

        Expect(AssistantError.InsufficientBudget, () => s.Work.Start(action, s.Scope, new ResourceUsage(101, 0, 0), Now));
        Expect(AssistantError.InvalidApproval, () => s.Work.Start(action, s.Scope, default, expires));
        Expect(AssistantError.DeadlineReached, () => s.Work.Start(action, s.Scope, default, s.Work.Deadline));
        Assert.Equal(Capacity, s.Work.Available);
    }

    [Fact]
    public void Start_ParallelClicks_ConsumesApprovalOnce()
    {
        ExecutionStep step = Step(Write);
        Scenario s = new Scenario(step);
        ActionBinding action = s.Bind(step);
        Guid id = s.Work.RequestApproval(action, s.Scope, Now, Now.AddMinutes(2));
        s.Work.Approve(id, action, s.Scope, Now);
        int started = 0;

        Parallel.For(0, 12, index =>
        {
            try
            {
                s.Work.Start(action, s.Scope, default, Now);
                Interlocked.Increment(ref started);
            }
            catch (AssistantException error) when (error.Error == AssistantError.InvalidTransition) { }
        });

        Assert.Equal(1, started);
    }
}
