namespace Housing.Domain.Invoices;

/// <summary>One line of an invoice. Names are left empty for rent; the presenter prints them in the owner's language.</summary>
/// <param name="Kind">Rent, a charge item or an extra.</param>
/// <param name="Name">The charge item's name or the extra's description; null for rent.</param>
/// <param name="ChargeItemId">The charge item, for charge lines.</param>
/// <param name="ExtraChargeId">The extra, for extra lines.</param>
/// <param name="Month">The month a rent or monthly charge line is for; null for metered and extra lines.</param>
/// <param name="Days">Days charged in that month for a prorated line; negative for a refund after a move-out; null for whole-month lines.</param>
/// <param name="Quantity">Units, people, rooms or extras.</param>
/// <param name="Unit">The unit for metered lines, such as "kWh".</param>
/// <param name="UnitPriceVnd">The price used, kept even if the price changes later.</param>
/// <param name="AmountVnd">The line's amount, rounded to 1,000 VND; negative for a refund.</param>
/// <param name="MeterSegments">The readings behind a metered line; empty for the others.</param>
public sealed record InvoiceLine(
    LineKind Kind,
    string? Name,
    Id<ChargeItem>? ChargeItemId,
    Id<ExtraCharge>? ExtraChargeId,
    DateOnly? Month,
    int? Days,
    decimal Quantity,
    string? Unit,
    decimal UnitPriceVnd,
    decimal AmountVnd,
    IReadOnlyList<MeterSegment> MeterSegments);
