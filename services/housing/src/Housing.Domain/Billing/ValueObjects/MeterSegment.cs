namespace Housing.Domain.Billing.ValueObjects;

/// <summary>The part of one meter's usage billed on an invoice line.</summary>
/// <param name="MeterId">The meter.</param>
/// <param name="From">The reading the usage starts at.</param>
/// <param name="To">The reading the usage ends at.</param>
/// <param name="Share">This room's share of the meter, 1 for a meter of its own.</param>
public sealed record MeterSegment(Guid MeterId, MeterReading From, MeterReading To, decimal Share)
{
    /// <summary>The room's usage: (To − From) × Share.</summary>
    public decimal Usage => (To.Value - From.Value) * Share;
}
