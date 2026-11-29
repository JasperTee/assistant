namespace Housing.Domain.Exceptions;

/// <summary>
/// Every business rule the housing service can refuse (ADR-15). Numbered in ranges like HTTP status codes:
/// 1xx rooms and leases (<see cref="RoomException"/>), 2xx people (<see cref="PersonException"/>),
/// 3xx invoices, charges and meters (<see cref="InvoiceException"/>).
/// </summary>
public enum HousingErrorCode
{
    // 10x: rooms

    /// <summary>The area already has a room with that name.</summary>
    DuplicateRoomName = 101,

    /// <summary>The room already has a lease in force.</summary>
    RoomAlreadyLet = 102,

    /// <summary>The room has no lease in force.</summary>
    NoLeaseInForce = 103,

    /// <summary>A new lease would start before the last one ended.</summary>
    LeaseStartsBeforeLastEnded = 104,

    /// <summary>The person already lives in a room of this area.</summary>
    ResidentLivesElsewhere = 105,

    /// <summary>The person does not live in this room.</summary>
    ResidentNotFound = 106,

    // 11x: leases

    /// <summary>The leaseholder has no phone number.</summary>
    HolderNeedsPhone = 111,

    /// <summary>The lease would end before it starts.</summary>
    LeaseEndsBeforeStart = 112,

    /// <summary>The lease has already ended.</summary>
    LeaseAlreadyEnded = 113,

    // 20x: people

    /// <summary>An owner must have a phone number.</summary>
    OwnerNeedsPhone = 201,

    /// <summary>A residence registration would expire before it was made.</summary>
    RegistrationExpiresBeforeStart = 202,

    // 30x: invoices

    /// <summary>The lease does not belong to this room.</summary>
    LeaseNotForRoom = 301,

    /// <summary>The rent month is outside the lease.</summary>
    MonthOutsideLease = 302,

    /// <summary>Only a draft can be issued.</summary>
    InvoiceNotDraft = 303,

    /// <summary>Only an issued invoice can be voided.</summary>
    InvoiceNotIssued = 304,

    // 31x: charge items

    /// <summary>The area already has a charge item with that name.</summary>
    DuplicateChargeItem = 311,

    /// <summary>The charge item is not in this area.</summary>
    ChargeItemNotFound = 312,

    /// <summary>A metered charge needs a unit such as kWh.</summary>
    MeteredChargeNeedsUnit = 313,

    /// <summary>A metered charge follows its readings, so it cannot be prorated by days.</summary>
    MeteredChargeCannotProrate = 314,

    /// <summary>The charge item is not metered, so it cannot have a meter.</summary>
    ChargeNotMetered = 315,

    // 32x: meters

    /// <summary>The meter is not in this area.</summary>
    MeterNotFound = 321,

    /// <summary>The meter has been retired.</summary>
    MeterRetired = 322,

    /// <summary>The reading is dated before the meter's last reading.</summary>
    ReadingBeforeLast = 323,

    /// <summary>The reading is lower than the meter's last reading.</summary>
    ReadingLowerThanLast = 324,

    /// <summary>A let room's meter has no reading since the last invoice.</summary>
    MissingReading = 325,
}
