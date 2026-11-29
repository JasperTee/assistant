namespace Housing.Domain.Invoices;

/// <summary>
/// One amount on a room's tab or on an invoice (ADR-18): a name, an amount, an optional note and the period it is billed in.
/// Whether it is rent, a fee or the owner's item follows from <see cref="FeeId"/> and <see cref="CoversMonth"/>.
/// Rent and fee items also keep how they were worked out, so the invoice can print it and later invoices can continue from it.
/// </summary>
/// <param name="Id">The item's id.</param>
/// <param name="Name">The fee's name or the owner's label ("Late payment"); null for rent, which the presenter names.</param>
/// <param name="AmountVnd">The amount in VND; negative for a refund or a credit.</param>
/// <param name="Period">The month whose invoice it goes on (first day of that month).</param>
/// <param name="Note">A note printed on the invoice, such as "3 days late".</param>
/// <param name="FeeId">The area's fee, for fee items.</param>
/// <param name="CoversMonth">The month a rent or monthly fee item pays for (first day); null for metered and manual items.</param>
/// <param name="Days">Rent days charged in that month; negative for a refund after a move-out.</param>
/// <param name="Quantity">Units, people or rooms, for fee items.</param>
/// <param name="Unit">The unit of a metered fee, such as "kWh".</param>
/// <param name="UnitPriceVnd">The price used, kept even if the fee's price changes later.</param>
/// <param name="MeterSegments">The readings behind a metered item.</param>
public sealed record ChargeItem(
    Guid Id,
    string? Name,
    decimal AmountVnd,
    DateOnly Period,
    string? Note = null,
    Guid? FeeId = null,
    DateOnly? CoversMonth = null,
    int? Days = null,
    decimal? Quantity = null,
    string? Unit = null,
    decimal? UnitPriceVnd = null,
    IReadOnlyList<MeterSegment>? MeterSegments = null);
