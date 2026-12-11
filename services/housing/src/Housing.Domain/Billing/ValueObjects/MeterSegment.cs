namespace Housing.Domain.Billing.ValueObjects;

/// <summary>The usage of one meter billed on an invoice line: from one reading to another (ADR-31).</summary>
/// <param name="MeterId">The meter.</param>
/// <param name="From">The reading the usage starts at.</param>
/// <param name="To">The reading the usage ends at.</param>
/// <param name="Deducted">True for a meter behind this room's: its usage is taken off, another room pays it (ADR-61).</param>
public sealed record MeterSegment(Guid MeterId, MeterReading From, MeterReading To, bool Deducted = false)
{
    /// <summary>The usage: To − From.</summary>
    public int Usage => To.Value - From.Value;
}
