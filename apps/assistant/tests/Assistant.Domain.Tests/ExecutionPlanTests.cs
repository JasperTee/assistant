using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ExecutionPlanTests
{
    [Fact]
    public void Constructor_InvalidGraph_RejectsBeforeWorkStarts()
    {
        Guid a = Guid.CreateVersion7();
        Guid b = Guid.CreateVersion7();
        ExecutionStep first = new ExecutionStep(a, "read", ExecutionStrategy.Direct, b);
        ExecutionStep second = new ExecutionStep(b, "read", ExecutionStrategy.Direct, a);

        Expect(AssistantError.InvalidPlan, () => _ = new Scenario());
        Expect(AssistantError.InvalidPlan, () => _ = new Scenario(first));
        Expect(AssistantError.InvalidPlan, () => _ = new Scenario(first, first));
        Expect(AssistantError.InvalidPlan, () => _ = new Scenario(first, second, Step(Read)));
        Expect(AssistantError.InvalidPlan, () => _ = new ExecutionStep(a, "read", ExecutionStrategy.Direct, b, b));
    }

    [Theory]
    [InlineData(RiskLevel.Forbidden)]
    [InlineData((RiskLevel)99)]
    public void Constructor_ForbiddenOrUnknown_RefusesPlan(RiskLevel risk)
    {
        ActionPolicy policy = new ActionPolicy("blocked", 1, risk);
        ActionScope scope = new ActionScope(Guid.CreateVersion7(), [policy]);

        Expect(AssistantError.AccessDenied, () => _ = new ExecutionPlan(scope, new AnalysisLimits(1, 0, 1, 1), [Step(policy)]));
        Expect(AssistantError.AccessDenied, () => _ = new Scenario(Step(policy)));
        Expect(AssistantError.AccessDenied, () => _ = new ActionScope(scope.OwnerId, [policy, policy]));
        Expect(AssistantError.AccessDenied, () => _ = new Scenario(Step(Read with { Operation = "READ" })));
    }

    [Fact]
    public void Start_DependentStep_NeedsVerifiedPrerequisiteEvenIfInputArrayChanges()
    {
        ExecutionStep first = Step(Read);
        Guid[] ids = [first.Id];
        ExecutionStep second = Step(Read, ids);
        Scenario s = new Scenario(second, first);
        ids[0] = Guid.Empty;
        ActionBinding action = s.Bind(second);

        Expect(AssistantError.PrerequisiteMissing, () => s.Work.Start(action, s.Scope, default, Now));
        Attempt attempt = s.Work.Start(s.Bind(first), s.Scope, default, Now);
        Expect(AssistantError.PrerequisiteMissing, () => s.Work.Start(action, s.Scope, default, Now));
        s.Work.Finish(attempt, AttemptOutcome.Succeeded, Now);
        Attempt final = s.Work.Start(action, s.Scope, default, Now);
        s.Work.Finish(final, AttemptOutcome.Succeeded, Now);

        Assert.Equal(ExecutionStatus.Succeeded, s.Work.Status);
        Assert.Equal(Capacity, s.Work.Available);
    }

    [Fact]
    public void AddChild_UntrustedExpansion_RespectsDepthScopeAndPlanVersion()
    {
        ExecutionStep root = new ExecutionStep(Guid.CreateVersion7(), "analyze", ExecutionStrategy.BoundedAnalysis);
        ExecutionStep write = Step(Write);
        Scenario s = new Scenario(root, write);
        ActionBinding action = s.Bind(write);
        Guid approval = s.Work.RequestApproval(action, s.Scope, Now, s.Work.Deadline);
        s.Work.Approve(approval, action, s.Scope, Now);
        Attempt parent = s.Work.Start(s.Bind(root), s.Scope, default, Now);
        ExecutionStep child = new ExecutionStep(Guid.CreateVersion7(), "analyze", ExecutionStrategy.BoundedAnalysis, root.Id);

        Expect(AssistantError.AccessDenied, () => s.Work.AddChild(parent, Step(Write, root.Id), Now));
        Expect(AssistantError.InvalidPlan, () => s.Work.AddChild(parent, Step(Read), Now));
        Assert.Equal(1, s.Work.PlanVersion);
        s.Work.AddChild(parent, child, Now);
        Assert.Equal(2, s.Work.PlanVersion);
        Expect(AssistantError.AccessDenied, () => s.Work.Start(action, s.Scope, default, Now));
        Expect(AssistantError.InvalidApproval, () => s.Work.Start(s.Bind(write), s.Scope, default, Now));
        Expect(AssistantError.PrerequisiteMissing, () => s.Work.Start(s.Bind(child), s.Scope, default, Now));
        s.Work.Finish(parent, AttemptOutcome.Succeeded, Now);
        Attempt second = s.Work.Start(s.Bind(child), s.Scope, default, Now);

        Expect(AssistantError.AnalysisLimit, () => s.Work.AddChild(second, Step(Read, child.Id), Now));
        Assert.Equal(StepStatus.Succeeded, s.Work.Inspect(root.Id).Status);
    }

    [Theory]
    [InlineData(ExecutionStrategy.Retrieval)]
    [InlineData(ExecutionStrategy.BoundedAnalysis)]
    [InlineData((ExecutionStrategy)99)]
    public void Constructor_AnalysisOrUnknownStrategy_CannotWrite(ExecutionStrategy strategy)
    {
        Expect(AssistantError.AccessDenied, () => _ = new Scenario(new ExecutionStep(Guid.CreateVersion7(), "write", strategy)));
    }
}
