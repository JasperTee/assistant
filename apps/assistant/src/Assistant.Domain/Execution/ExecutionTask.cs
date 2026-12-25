namespace Assistant.Domain.Execution;

/// <summary>Tracks the operations chosen so far for a single task.</summary>
public sealed class ExecutionTask
{
    private readonly List<ExecutionStep> _steps = [];

    public ExecutionTask()
    {
        Steps = _steps.AsReadOnly();
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public IReadOnlyList<ExecutionStep> Steps { get; }

    public ExecutionStep AddStep(string operation)
    {
        ExecutionStep step = new ExecutionStep(operation);
        _steps.Add(step);
        return step;
    }
}
