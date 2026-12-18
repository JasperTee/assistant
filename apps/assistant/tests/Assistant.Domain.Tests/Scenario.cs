namespace Assistant.Domain.Tests;

internal sealed class Scenario
{
    public static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly ActionPolicy Read = new ActionPolicy("read", 1, RiskLevel.Read);
    public static readonly ActionPolicy Write = new ActionPolicy("write", 1, RiskLevel.WriteSelf);
    public static readonly ActionPolicy Send = new ActionPolicy("send", 1, RiskLevel.External);
    public static readonly ActionPolicy Analyze = new ActionPolicy("analyze", 1, RiskLevel.Read);
    public static readonly ResourceUsage Capacity = new ResourceUsage(100, 5, 80);

    public Scenario(params ExecutionStep[] steps)
    {
        Scope = new ActionScope(Guid.CreateVersion7(), [Read, Write, Send, Analyze]);
        Plan = new ExecutionPlan(Scope, new AnalysisLimits(5, 1, 2, 2), steps);
        Work = new ExecutionTask(Guid.CreateVersion7(), Plan, Now.AddHours(1), Capacity);
    }

    public ActionScope Scope { get; }
    public ExecutionPlan Plan { get; }
    public ExecutionTask Work { get; }

    public ActionBinding Bind(ExecutionStep step) => new ActionBinding(Scope.OwnerId, Work.Id, step.Id,
        Work.PlanVersion, new[] { Read, Write, Send, Analyze }.Single(policy => policy.Operation == step.Operation),
        "target", "argument-reference", "revision");

    public static ExecutionStep Step(ActionPolicy policy, params Guid[] dependencies) =>
        new ExecutionStep(Guid.CreateVersion7(), policy.Operation, ExecutionStrategy.Direct, dependencies);

    public static void Expect(AssistantError error, Action change) =>
        Assert.Equal(error, Assert.Throws<AssistantException>(change).Error);
}
