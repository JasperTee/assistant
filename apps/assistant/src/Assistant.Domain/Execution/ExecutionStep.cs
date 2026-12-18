namespace Assistant.Domain.Execution;

/// <summary>Immutable step definition. Mutable progress belongs to the executing task.</summary>
public sealed class ExecutionStep
{
    public ExecutionStep(Guid id, string operation, ExecutionStrategy strategy, params Guid[] prerequisites)
    {
        ArgumentNullException.ThrowIfNull(prerequisites);
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(operation)
            || prerequisites.Distinct().Count() != prerequisites.Length)
        {
            throw new AssistantException(AssistantError.InvalidPlan);
        }

        Id = id;
        Operation = operation;
        Strategy = strategy;
        Prerequisites = Array.AsReadOnly(prerequisites.ToArray());
    }

    public Guid Id { get; }
    public string Operation { get; }
    public ExecutionStrategy Strategy { get; }
    public IReadOnlyList<Guid> Prerequisites { get; }
}
