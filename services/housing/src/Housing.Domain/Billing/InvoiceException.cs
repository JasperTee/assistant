namespace Housing.Domain.Billing;

/// <summary>A rule about billing was broken: 30x invoices, 31x charge types, 32x meters (ADR-15).</summary>
public sealed class InvoiceException : HousingException
{
    public static readonly HousingError MoveInOutsidePeriod = new HousingError(302, "A move-in day must be inside the invoice's period, from the collection day to the day before the next one.");
    public static readonly HousingError InvoiceNotDraft = new HousingError(303, "Only a draft invoice can be issued or removed; issued invoices never change, a wrong one is voided.");
    public static readonly HousingError InvoiceNotIssued = new HousingError(304, "Only an issued invoice can be paid, voided or given its image.");
    public static readonly HousingError InvoiceHasPayments = new HousingError(305, "An invoice that has payments cannot be voided.");
    public static readonly HousingError PaymentOverBalance = new HousingError(306, "A payment goes the way the balance does and is never more than it: the tenant pays what is owed, the owner pays back what the tenant is owed.");
    public static readonly HousingError ChargeNotOnTab = new HousingError(307, "Only an item waiting on the tab or on a draft can be cancelled; an issued item is fixed by voiding its invoice.");
    public static readonly HousingError InvoiceNotFound = new HousingError(308, "The owner has no invoice with this number, or the room has no draft for this period.");
    public static readonly HousingError PaymentNotFound = new HousingError(309, "The invoice has no payment with this id.");

    public static readonly HousingError DuplicateChargeType = new HousingError(311, "A charge type's code must be unique within its area.");
    public static readonly HousingError ChargeTypeNotFound = new HousingError(312, "The area has no charge type with this code.");
    public static readonly HousingError MeteredTypeNeedsUnit = new HousingError(313, "A metered charge type needs a unit, such as kWh or m³.");
    public static readonly HousingError ChargeTypeInUse = new HousingError(314, "A charge type can be removed only when no meter measures it and no charge of it waits on a tab or a draft.");
    public static readonly HousingError ChargeTypeNotMetered = new HousingError(315, "Only a metered charge type can have a meter.");
    public static readonly HousingError PriceNeeded = new HousingError(316, "A metered or per-person charge type needs a price.");
    public static readonly HousingError PriceMissing = new HousingError(317, "A per-room charge needs the room's own price or a price for the whole area.");
    public static readonly HousingError AmountNeeded = new HousingError(318, "This charge type has no set price, so the amount must be given.");
    public static readonly HousingError PriceNotPerRoom = new HousingError(319, "Only a per-room or manual charge type can have a room's own price.");

    public static readonly HousingError MeterNotFound = new HousingError(321, "The room has no meter in use for this charge type.");
    public static readonly HousingError MeterRetired = new HousingError(322, "A retired meter takes no more readings.");
    public static readonly HousingError ReadingBeforeLast = new HousingError(323, "A meter reading cannot be dated before the meter's last reading.");
    public static readonly HousingError ReadingLowerThanLast = new HousingError(324, "A meter reading cannot be lower than the meter's last reading; meters only count up.");
    public static readonly HousingError MissingReading = new HousingError(325, "Every meter in use of a room needs a reading since the last invoice before a new invoice can be made.");
    public static readonly HousingError MeterAlreadyInUse = new HousingError(326, "A room has one meter in use per metered charge type; replace it to change it.");
    public static readonly HousingError MeterBilled = new HousingError(327, "A meter whose usage is on an invoice cannot be removed; replace it instead.");
    public static readonly HousingError ReadingNotRemovable = new HousingError(328, "Only the last reading of a meter in use can be removed, and not its install reading or a reading on an invoice.");
    public static readonly HousingError LeaseTypeFixed = new HousingError(329, "The charge types coded RENT and DEPOSIT take a lease's rent and deposit: their codes never change and they cannot be removed.");
    public static readonly HousingError DraftWaiting = new HousingError(330, "A room has one draft at a time: issue or remove it before the next reading, another period's draft, a void or removing the room.");
    public static readonly HousingError EarlierMonthVoided = new HousingError(331, "An earlier month's invoice was voided and not made again: make it again before a later month's, or before the last resident moves out.");
    public static readonly HousingError TypeForEveryKind = new HousingError(332, "Only a per-room or per-person charge type other than RENT can be limited to kinds of room: a metered one is paid by the rooms with its meter, a manual one is added by hand.");
    public static readonly HousingError MeterCannotBeBehind = new HousingError(333, "A meter can only be behind the meter in use another room of the area has for the same charge type, one level deep: not behind a meter that is itself behind another.");
    public static readonly HousingError MoreUsedBehind = new HousingError(334, "The meters behind this room's cannot show more usage than its own; one of the readings is wrong.");
    public static readonly HousingError MeterStillBehind = new HousingError(335, "This room's meter is behind another room's: bill that room up to this meter's last reading, then take the meter out from behind it.");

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
