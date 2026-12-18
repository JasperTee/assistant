namespace Assistant.Domain.Budget;

/// <summary>Reservations are keyed by attempt. Only a verified settlement releases unused capacity.</summary>
internal sealed class ExecutionBudget(ResourceUsage capacity)
{
    private readonly Dictionary<Guid, ResourceUsage> _reservations = [];

    public ResourceUsage Available { get; private set; } = capacity;

    public void Reserve(Guid attemptId, ResourceUsage requested)
    {
        if (!requested.Fits(Available))
        {
            throw new AssistantException(AssistantError.InsufficientBudget);
        }

        _reservations.Add(attemptId, requested);
        Available = Available.Subtract(requested);
    }

    public void Settle(Guid attemptId, ResourceUsage actual)
    {
        if (!_reservations.TryGetValue(attemptId, out ResourceUsage reserved) || !actual.Fits(reserved))
        {
            throw new AssistantException(AssistantError.InvalidSettlement);
        }

        Available = Available.Add(reserved.Subtract(actual));
        _reservations.Remove(attemptId);
    }
}
