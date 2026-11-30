namespace Housing.Domain.Billing.ValueObjects;

/// <summary>One reading of a meter.</summary>
/// <param name="ReadOn">The day it was read.</param>
/// <param name="Value">The whole number shown on the meter.</param>
public sealed record MeterReading(DateOnly ReadOn, int Value);
