namespace Housing.Domain.Exceptions;

/// <summary>Every business rule the housing service can refuse, grouped by the exception that carries it (ADR-15).</summary>
public enum HousingErrorCode
{
    // AreaException

    /// <summary>The area already has a room with that name.</summary>
    DuplicateRoomName,

    /// <summary>The area already has a charge item with that name.</summary>
    DuplicateChargeItem,

    // RoomException

    /// <summary>The room already has a lease in force.</summary>
    RoomAlreadyLet,

    /// <summary>The room has no lease in force.</summary>
    NoLeaseInForce,

    /// <summary>A new lease would start before the last one ended.</summary>
    LeaseStartsBeforeLastEnded,

    /// <summary>The person already lives in a room of this area.</summary>
    ResidentLivesElsewhere,

    /// <summary>The person does not live in this room.</summary>
    ResidentNotFound,

    // LeaseException

    /// <summary>The leaseholder has no phone number.</summary>
    HolderNeedsPhone,

    /// <summary>The lease would end before it starts.</summary>
    LeaseEndsBeforeStart,

    /// <summary>The lease has already ended.</summary>
    LeaseAlreadyEnded,

    // PersonException

    /// <summary>An owner must have a phone number.</summary>
    OwnerNeedsPhone,

    /// <summary>A residence registration would expire before it was made.</summary>
    RegistrationExpiresBeforeStart,

    // ChargeException

    /// <summary>The charge item is not in this area.</summary>
    ChargeItemNotFound,

    /// <summary>A metered charge needs a unit such as kWh.</summary>
    MeteredChargeNeedsUnit,

    /// <summary>A metered charge follows its readings, so it cannot be prorated by days.</summary>
    MeteredChargeCannotProrate,

    /// <summary>The charge item is not metered, so it cannot have a meter.</summary>
    ChargeNotMetered,

    // MeterException

    /// <summary>The meter is not in this area.</summary>
    MeterNotFound,

    /// <summary>The meter has been retired.</summary>
    MeterRetired,

    /// <summary>The reading is dated before the meter's last reading.</summary>
    ReadingBeforeLast,

    /// <summary>The reading is lower than the meter's last reading.</summary>
    ReadingLowerThanLast,

    /// <summary>A let room's meter has no reading since the last invoice.</summary>
    MissingReading,

    // InvoiceException

    /// <summary>The lease does not belong to this room.</summary>
    LeaseNotForRoom,

    /// <summary>The rent month is outside the lease.</summary>
    MonthOutsideLease,

    /// <summary>Only a draft can be issued.</summary>
    InvoiceNotDraft,

    /// <summary>Only an issued invoice can be voided.</summary>
    InvoiceNotIssued,
}
