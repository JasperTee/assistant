namespace Assistant.Domain.Budget;

/// <summary>Cost is expressed in consistent, indivisible units chosen by the host for the task.</summary>
public readonly record struct ResourceUsage
{
    public ResourceUsage(long tokens, long calls, long costUnits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tokens);
        ArgumentOutOfRangeException.ThrowIfNegative(calls);
        ArgumentOutOfRangeException.ThrowIfNegative(costUnits);
        Tokens = tokens;
        Calls = calls;
        CostUnits = costUnits;
    }

    public long Tokens { get; }
    public long Calls { get; }
    public long CostUnits { get; }

    internal bool Fits(ResourceUsage limit) =>
        Tokens <= limit.Tokens && Calls <= limit.Calls && CostUnits <= limit.CostUnits;

    internal ResourceUsage Subtract(ResourceUsage other) =>
        new ResourceUsage(Tokens - other.Tokens, Calls - other.Calls, CostUnits - other.CostUnits);

    internal ResourceUsage Add(ResourceUsage other) =>
        checked(new ResourceUsage(Tokens + other.Tokens, Calls + other.Calls, CostUnits + other.CostUnits));
}
