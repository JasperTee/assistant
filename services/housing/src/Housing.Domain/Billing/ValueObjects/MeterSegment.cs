namespace Housing.Domain.Billing.ValueObjects;

/// <summary>The usage of one meter billed on an invoice line: from one reading to another (ADR-31).</summary>
/// <param name="MeterId">The meter.</param>
/// <param name="From">The reading the usage starts at.</param>
/// <param name="To">The reading the usage ends at.</param>
public sealed record MeterSegment(Guid MeterId, MeterReading From, MeterReading To)
{
    /// <summary>The usage: To − From.</summary>
    public int Usage => To.Value - From.Value;
}
