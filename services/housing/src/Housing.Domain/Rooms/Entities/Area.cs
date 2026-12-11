namespace Housing.Domain.Rooms.Entities;

/// <summary>A rental area that belongs to one owner, with its rooms. Every change to its rooms goes through the area or the room (ADR-12).</summary>
public sealed class Area
{
    private readonly List<Room> _rooms = [];
    private readonly List<ChargeType> _chargeTypes = [];

    /// <summary>The code of the charge type a signed lease puts its rent on; it never changes (ADR-41).</summary>
    public const string RentCode = "RENT";

    /// <summary>The code of the charge type a signed lease puts its deposit on; it never changes (ADR-41).</summary>
    public const string DepositCode = "DEPOSIT";

    /// <summary>
    /// Create an area with no rooms yet. It starts with the default charge types (ADR-27): RENT "Rent" (per room), DEPOSIT "Deposit",
    /// PAPERWORK "Paperwork" and LATE "Late payment" (manual), none with a price; signing a lease sets a room's prices for RENT and
    /// DEPOSIT, whose codes never change (ADR-41). The names can be changed, such as into the owner's language.
    /// </summary>
    /// <param name="id">The area's id.</param>
    /// <param name="ownerId">The owner it belongs to.</param>
    /// <param name="code">The short code, such as "AT1"; unique among the owner's areas in use, which the Application ring checks.</param>
    /// <param name="name">The full name, such as "Riverside 1".</param>
    /// <param name="address">The street address; stored, not printed on invoices.</param>
    /// <param name="collectionDay">The day of the month rent is collected, 1 to 28.</param>
    /// <param name="dueDays">Days after the invoice is issued before it is late.</param>
    public Area(
        Guid id,
        Guid ownerId,
        string code,
        string name,
        string address,
        int collectionDay,
        int dueDays)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentOutOfRangeException.ThrowIfLessThan(collectionDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(collectionDay, 28);
        ArgumentOutOfRangeException.ThrowIfNegative(dueDays);
        CollectionDay = collectionDay;
        DueDays = dueDays;
        Id = id;
        OwnerId = ownerId;
        Code = Codes.Check(code);
        Name = name.Trim();
        Address = address.Trim();
        AddChargeType(RentCode, "Rent", ChargeMethod.PerRoom, unitPrice: null);
        AddChargeType(DepositCode, "Deposit", ChargeMethod.Manual, unitPrice: null);
        AddChargeType("PAPERWORK", "Paperwork", ChargeMethod.Manual, unitPrice: null);
        AddChargeType("LATE", "Late payment", ChargeMethod.Manual, unitPrice: null);
    }

    // for EF Core, which sets the other values and loads the charge types the area already has
    private Area(Guid id)
    {
        Id = id;
        Code = null!;
        Name = null!;
        Address = null!;
    }

    /// <summary>The area's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The owner this area belongs to.</summary>
    public Guid OwnerId { get; }

    /// <summary>The short code the owner and the app use, such as "AT1" (ADR-41).</summary>
    public string Code { get; private set; }

    /// <summary>The full name, such as "Riverside 1".</summary>
    public string Name { get; private set; }

    /// <summary>The street address.</summary>
    public string Address { get; }

    /// <summary>
    /// The day of the month rent is collected, 1 to 28. A billing period runs from this day to the day before it next month: rent and
    /// per-room and per-person charges are paid at its start for the period ahead, meters for the usage up to then (ADR-26).
    /// </summary>
    public int CollectionDay { get; }

    /// <summary>Days after the invoice is issued before it is late.</summary>
    public int DueDays { get; }

    /// <summary>The kinds of money this area takes, in the order they were added.</summary>
    public IReadOnlyList<ChargeType> ChargeTypes => _chargeTypes.AsReadOnly();

    /// <summary>The rooms a command loaded (not always all of them), in the order they were added.</summary>
    public IReadOnlyList<Room> Rooms => _rooms.AsReadOnly();

    /// <summary>The day the area was taken out of use, or null while it is in use (ADR-39).</summary>
    public DateOnly? RemovedOn { get; private set; }

    /// <summary>
    /// Take the area out of use once every room in it is removed; the area holds only the rooms a command loaded, so the Application
    /// ring checks the others in the database (<see cref="RoomException.AreaHasRoomsInUse"/>). Its rooms, invoices and charge types
    /// are kept; a removed area takes no new room or charge type, and another area may take its code (ADR-39, ADR-41).
    /// </summary>
    /// <param name="removedOn">The day it was taken out of use.</param>
    public void Remove(DateOnly removedOn)
    {
        EnsureInUse();
        if (_rooms.Exists(room => room.RemovedOn is null))
        {
            throw new RoomException(RoomException.AreaHasRoomsInUse);
        }

        RemovedOn = removedOn;
    }

    /// <summary>
    /// Change the area's code, such as from "AT1" to "AT01"; it must be new among the owner's areas in use, which the Application ring
    /// checks (<see cref="RoomException.DuplicateAreaCode"/>). Everything inside links by id, so nothing else changes (ADR-41).
    /// </summary>
    /// <param name="code">The new code.</param>
    public void ChangeCode(string code)
    {
        EnsureInUse();
        Code = Codes.Check(code);
    }

    /// <summary>Change the area's full name.</summary>
    /// <param name="name">The new name.</param>
    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        EnsureInUse();
        Name = name.Trim();
    }

    /// <summary>
    /// Add a room. Its code must be new among the rooms in use of this area; the area holds only the rooms a command loaded, so the
    /// Application ring checks the code in the database (<see cref="RoomException.DuplicateRoomCode"/>).
    /// </summary>
    /// <param name="code">The room's code, such as "P1".</param>
    /// <param name="name">The room's full name, such as "Room 1, ground floor"; two rooms may share one.</param>
    /// <param name="kind">What is let: a room, a kiosk, a house or an annex (ADR-60).</param>
    /// <returns>The new room.</returns>
    public Room AddRoom(string code, string name, RoomKind kind = RoomKind.Room)
    {
        EnsureInUse();
        Room room = new Room(this, Guid.CreateVersion7(), Codes.Check(code), name, kind);
        _rooms.Add(room);
        return room;
    }

    /// <summary>Add a kind of money this area takes; its code must be new in this area (<see cref="InvoiceException.DuplicateChargeType"/>).</summary>
    /// <param name="code">The short code, such as "ELEC".</param>
    /// <param name="name">The name printed on invoices, such as "Electricity".</param>
    /// <param name="method">Metered, per person, per room or manual.</param>
    /// <param name="unitPrice">The price per unit, per person or per room, or a manual charge's default; null where the method allows none.</param>
    /// <param name="unit">The unit for a metered type, such as "kWh"; null for the others.</param>
    /// <returns>The new charge type.</returns>
    public ChargeType AddChargeType(string code, string name, ChargeMethod method, decimal? unitPrice, string? unit = null)
    {
        EnsureInUse();
        string value = EnsureNewTypeCode(code);
        ChargeType item = new ChargeType(Guid.CreateVersion7(), value, name, method, unitPrice, unit);
        _chargeTypes.Add(item);
        return item;
    }

    /// <summary>
    /// Change a charge type's code, such as from "ELEC" to "POWER"; it must be new in this area. RENT and DEPOSIT keep theirs
    /// (<see cref="InvoiceException.LeaseTypeFixed"/>). Charges keep the type's id, so nothing else changes (ADR-41).
    /// </summary>
    /// <param name="chargeTypeId">The charge type.</param>
    /// <param name="code">The new code.</param>
    public void ChangeTypeCode(Guid chargeTypeId, string code)
    {
        EnsureInUse();
        ChargeType type = GetChargeType(chargeTypeId);
        EnsureNotLeaseType(type);
        string value = Codes.Check(code);
        if (value != type.Code)
        {
            type.ChangeCode(EnsureNewTypeCode(value));
        }
    }

    /// <summary>
    /// Let only some kinds of room pay a charge type, such as water by head for rooms and kiosks while a house pays by its meter
    /// (ADR-60). It applies from the next invoice. Only a per-room or per-person type other than RENT can be limited
    /// (<see cref="InvoiceException.TypeForEveryKind"/>).
    /// </summary>
    /// <param name="chargeTypeId">The charge type.</param>
    /// <param name="kinds">The kinds that pay it; none for every kind.</param>
    public void LimitChargeType(Guid chargeTypeId, IReadOnlyCollection<RoomKind> kinds)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        EnsureInUse();
        ChargeType type = GetChargeType(chargeTypeId);
        if (kinds.Count > 0 && (type.Method is not (ChargeMethod.PerRoom or ChargeMethod.PerPerson) || type.Code == RentCode))
        {
            throw new InvoiceException(InvoiceException.TypeForEveryKind, $"{type.Code} cannot be limited to kinds of room.");
        }

        type.LimitTo(kinds);
    }

    /// <summary>
    /// Remove a kind of money the area no longer takes, any but RENT and DEPOSIT (ADR-41). No meter may measure it and no charge of it may wait on
    /// a tab or a draft; the area holds only the rooms a command loaded, so the Application ring checks the others in the database.
    /// Issued and cancelled charges keep its name and id; rooms' own prices for it are no longer used (ADR-39).
    /// </summary>
    /// <param name="chargeTypeId">The charge type.</param>
    public void RemoveChargeType(Guid chargeTypeId)
    {
        ChargeType type = GetChargeType(chargeTypeId);
        EnsureNotLeaseType(type);
        if (_rooms.Exists(room => room.Uses(type.Id)))
        {
            throw new InvoiceException(InvoiceException.ChargeTypeInUse, $"{type.Code} is still used by a meter or a charge waiting to be issued.");
        }

        _chargeTypes.Remove(type);
    }

    private void EnsureInUse()
    {
        if (RemovedOn is not null)
        {
            throw new RoomException(RoomException.AreaRemoved, $"{Code} was removed on {RemovedOn}.");
        }
    }

    private string EnsureNewTypeCode(string code)
    {
        string value = Codes.Check(code);
        if (_chargeTypes.Exists(item => item.Code == value))
        {
            throw new InvoiceException(InvoiceException.DuplicateChargeType, $"{Code} already has a charge type coded {value}.");
        }

        return value;
    }

    private static void EnsureNotLeaseType(ChargeType type)
    {
        if (type.Code is RentCode or DepositCode)
        {
            throw new InvoiceException(InvoiceException.LeaseTypeFixed);
        }
    }

    // the type with this code; every area has RENT and DEPOSIT, which never change their code or go away
    internal ChargeType FindChargeType(string code) => _chargeTypes.Single(item => item.Code == code);

    internal ChargeType GetChargeType(Guid chargeTypeId) =>
        _chargeTypes.Find(item => item.Id == chargeTypeId) ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound);
}
