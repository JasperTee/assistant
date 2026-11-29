namespace Housing.Domain.Models;

/// <summary>One reading of a room's electricity sub-meter.</summary>
/// <param name="ReadOn">The day the meter was read.</param>
/// <param name="Value">The number shown on the meter, in kWh; meters show whole numbers.</param>
/// <param name="Reason">Why the meter was read.</param>
public sealed record MeterReading(DateOnly ReadOn, int Value, ReadingReason Reason);
