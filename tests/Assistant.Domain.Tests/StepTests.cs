using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

public class StepTests
{
    [Fact]
    public void Complete_RepeatedOperation_OnlyCompletesTheRequestedStep()
    {
        ExecutionTask task = new ExecutionTask();
        ExecutionStep first = task.AddStep("housing.invoice.get");
        ExecutionStep second = task.AddStep("housing.invoice.get");

        first.Complete();
        first.Complete();

        Assert.Equal(7, task.Id.Version);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal([first, second], task.Steps);
        Assert.Equal("housing.invoice.get", first.Operation);
        Assert.True(first.IsCompleted);
        Assert.False(second.IsCompleted);
        Assert.Throws<NotSupportedException>(() => ((IList<ExecutionStep>)task.Steps).Clear());
    }

    [Fact]
    public void AddStep_BlankOperation_DoesNotCreateAStep()
    {
        ExecutionTask task = new ExecutionTask();

        Expect.Rule<AssistantException>(AssistantException.InvalidOperationName, () => task.AddStep(" "));

        Assert.Empty(task.Steps);
    }
}
