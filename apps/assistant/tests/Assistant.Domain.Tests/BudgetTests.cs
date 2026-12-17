using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class BudgetTests
{
    [Fact]
    public void Start_ParallelChildren_OnlyOneCanReserveTheRemainingCapacity()
    {
        ExecutionStep root = new ExecutionStep(Guid.CreateVersion7(), "analyze", ExecutionStrategy.BoundedAnalysis);
        Scenario s = new Scenario(root);
        Attempt parent = s.Work.Start(s.Bind(root), s.Scope, default, Now);
        ExecutionStep[] children = [Step(Read, root.Id), Step(Read, root.Id)];
        foreach (ExecutionStep child in children)
        {
            s.Work.AddChild(parent, child, Now);
        }

        s.Work.Finish(parent, AttemptOutcome.Succeeded, Now);
        int accepted = 0;
        Parallel.ForEach(children, child =>
        {
            try
            {
                s.Work.Start(s.Bind(child), s.Scope, Capacity, Now);
                Interlocked.Increment(ref accepted);
            }
            catch (AssistantException error) when (error.Error == AssistantError.InsufficientBudget) { }
        });

        Assert.Equal(1, accepted);
        Assert.Equal(default, s.Work.Available);
        Assert.Single(children, child => s.Work.Inspect(child.Id).Status == StepStatus.Pending);
    }

    [Fact]
    public void Settle_UnknownCharge_HoldsCapacityUntilVerifiedOnce()
    {
        ExecutionStep step = Step(Read);
        Scenario s = new Scenario(step);
        Attempt first = s.Work.Start(s.Bind(step), s.Scope, Capacity, Now);

        Expect(AssistantError.InvalidSettlement, () => s.Work.Settle(first.Id, default));
        s.Work.Finish(first, AttemptOutcome.SafeToRetry, Now, Now);
        Expect(AssistantError.InsufficientBudget, () => s.Work.Start(s.Bind(step), s.Scope, Capacity, Now));
        Expect(AssistantError.InvalidSettlement, () => s.Work.Settle(first.Id, new ResourceUsage(60, 2, 81)));
        Assert.Equal(default, s.Work.Available);
        s.Work.Settle(first.Id, new ResourceUsage(60, 2, 30));
        Expect(AssistantError.InvalidSettlement, () => s.Work.Settle(first.Id, default));

        Assert.Equal(new ResourceUsage(40, 3, 50), s.Work.Available);
        s.Work.Start(s.Bind(step), s.Scope, s.Work.Available, Now);
        Assert.Equal(default, s.Work.Available);
    }

    [Theory]
    [InlineData(101, 1, 1)]
    [InlineData(10, 6, 1)]
    [InlineData(10, 1, 81)]
    public void Start_OverAnyLimit_FailsWithoutMutation(int tokens, int calls, int cost)
    {
        ExecutionStep step = Step(Read);
        Scenario s = new Scenario(step);
        ResourceUsage request = new ResourceUsage(tokens, calls, cost);

        Expect(AssistantError.InsufficientBudget, () => s.Work.Start(s.Bind(step), s.Scope, request, Now));

        Assert.Equal(Capacity, s.Work.Available);
        Assert.Equal(ExecutionStatus.Pending, s.Work.Status);
    }

    [Fact]
    public void Start_ConcurrencyLimit_DoesNotSpendOnRejectedWork()
    {
        ExecutionStep first = Step(Read);
        ExecutionStep second = Step(Read);
        ExecutionStep third = Step(Read);
        Scenario s = new Scenario(first, second, third);
        Attempt a = s.Work.Start(s.Bind(first), s.Scope, default, Now);
        s.Work.Start(s.Bind(second), s.Scope, default, Now);

        Expect(AssistantError.AnalysisLimit, () => s.Work.Start(s.Bind(third), s.Scope, Capacity, Now));
        Assert.Equal(Capacity, s.Work.Available);
        s.Work.Finish(a, AttemptOutcome.Succeeded, Now);

        s.Work.Start(s.Bind(third), s.Scope, Capacity, Now);
        Assert.Equal(default, s.Work.Available);
    }
}
