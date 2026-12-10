namespace Housing.Domain.Billing.ValueObjects;

/// <summary>One reading of a meter.</summary>
/// <param name="ReadOn">The day it was read.</param>
/// <param name="Value">The whole number shown on the meter.</param>
public sealed record MeterReading(DateOnly ReadOn, int Value)
{
    /// <summary>True when this reading was taken before the other one; a meter nobody used shows the same number on a later day.</summary>
    /// <param name="other">Another reading of the same meter.</param>
    /// <returns>Whether it comes first.</returns>
    public bool IsBefore(MeterReading other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return (ReadOn, Value).CompareTo((other.ReadOn, other.Value)) < 0;
    }
}
