namespace Assistant.Domain.Execution;

/// <summary>Build the ordered steps before scheduling. Scheduled operations are fixed.</summary>
public sealed class ExecutionTask
{
    private readonly List<ExecutionStep>? _draftSteps;

    public ExecutionTask()
    {
        _draftSteps = [];
        Steps = _draftSteps.AsReadOnly();
    }

    internal ExecutionTask(ExecutionTask source)
    {
        Steps = Array.AsReadOnly(source.Steps.Select(step => new ExecutionStep(step.Operation)).ToArray());
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public IReadOnlyList<ExecutionStep> Steps { get; }

    public ExecutionStep AddStep(string operation)
    {
        if (_draftSteps is null)
        {
            throw new InvalidOperationException("A schedule's operations are fixed when the schedule is created.");
        }

        ExecutionStep step = new ExecutionStep(operation);
        _draftSteps.Add(step);
        return step;
    }
}
