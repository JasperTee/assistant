namespace Housing.Domain.Exceptions;

/// <summary>A rule about billing was broken: 30x invoices, 31x fees, 32x meters (ADR-15).</summary>
public sealed class InvoiceException : HousingException
{
    public static readonly HousingError LeaseNotForRoom = new(301, "An invoice can only be made for a lease of the same room.");
    public static readonly HousingError MonthOutsideLease = new(302, "An invoice can only be made for a month inside the lease.");
    public static readonly HousingError InvoiceNotDraft = new(303, "Only a draft invoice can be issued; issued invoices never change.");
    public static readonly HousingError InvoiceNotIssued = new(304, "Only an issued invoice can be paid or voided.");
    public static readonly HousingError InvoiceHasPayments = new(305, "An invoice that has payments cannot be voided.");
    public static readonly HousingError PaymentOverBalance = new(306, "A payment cannot be more than what the invoice still owes.");
    public static readonly HousingError ChargeNotOnTab = new(307, "Only an item waiting on the tab or on a draft can be cancelled; an issued item is fixed by voiding its invoice.");
    public static readonly HousingError InvoiceNotFound = new(308, "The owner has no invoice with this id.");

    public static readonly HousingError DuplicateFee = new(311, "A charge name must be unique within its area.");
    public static readonly HousingError FeeNotFound = new(312, "The fee does not belong to this area.");
    public static readonly HousingError MeteredFeeNeedsUnit = new(313, "A metered charge needs a unit, such as kWh or m³.");
    public static readonly HousingError FeeNotMetered = new(315, "Only a metered charge can have a meter.");

    public static readonly HousingError MeterNotFound = new(321, "The meter does not belong to this area.");
    public static readonly HousingError MeterRetired = new(322, "A retired meter takes no more readings and cannot be attached to a room.");
    public static readonly HousingError ReadingBeforeLast = new(323, "A meter reading cannot be dated before the meter's last reading.");
    public static readonly HousingError ReadingLowerThanLast = new(324, "A meter reading cannot be lower than the meter's last reading; meters only count up.");
    public static readonly HousingError MissingReading = new(325, "Every meter of a let room needs a reading since the last invoice before a new invoice can be made.");

    /// <summary>Create the exception.</summary>
    /// <param name="error">Which rule, one of the fields above.</param>
    /// <param name="message">Facts the caller may not know; null to use the rule's explanation.</param>
    /// <param name="meterIds">The meters involved, such as those missing a reading; empty if none.</param>
    public InvoiceException(HousingError error, string? message = null, IReadOnlyList<Guid>? meterIds = null)
        : base(error, message, 300)
    {
        MeterIds = meterIds ?? [];
    }

    /// <summary>The meters involved; for <see cref="MissingReading"/>, the meters that need a new reading.</summary>
    public IReadOnlyList<Guid> MeterIds { get; }
}
