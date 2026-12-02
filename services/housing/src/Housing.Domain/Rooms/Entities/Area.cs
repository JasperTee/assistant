namespace Housing.Domain.Rooms.Entities;

/// <summary>A rental area that belongs to one owner, with its rooms. Every change to its rooms goes through the area or the room (ADR-12).</summary>
public sealed class Area
{
    private readonly List<Room> _rooms = [];
    private readonly List<ChargeType> _chargeTypes = [];

    // the charge types a signed lease fills in for each room, found by name (ADR-40)
    internal const string RentName = "Rent";
    internal const string DepositName = "Deposit";

    /// <summary>
    /// Create an area with no rooms yet. It starts with the default charge types (ADR-27): "Rent" (per room), "Deposit", "Paperwork"
    /// and "Late payment" (manual), none with a price; signing a lease sets a room's prices for the types named "Rent" and "Deposit"
    /// (ADR-40). The app shows these names in the owner's language.
    /// </summary>
    /// <param name="id">The area's id.</param>
    /// <param name="ownerId">The owner it belongs to.</param>
    /// <param name="name">The name, unique among the owner's areas, such as "Riverside 1".</param>
    /// <param name="address">The street address; stored, not printed on invoices.</param>
    /// <param name="collectionDay">The day of the month rent is collected, 1 to 28.</param>
    /// <param name="dueDays">Days after the invoice is issued before it is late.</param>
    public Area(
        Guid id,
        Guid ownerId,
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
        Name = name.Trim();
        Address = address.Trim();
        AddChargeType(RentName, ChargeMethod.PerRoom, unitPrice: null);
        AddChargeType(DepositName, ChargeMethod.Manual, unitPrice: null);
        AddChargeType("Paperwork", ChargeMethod.Manual, unitPrice: null);
        AddChargeType("Late payment", ChargeMethod.Manual, unitPrice: null);
    }

    // for EF Core, which sets the other values and loads the charge types the area already has
    private Area(Guid id)
    {
        Id = id;
        Name = null!;
        Address = null!;
    }

    /// <summary>The area's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The owner this area belongs to.</summary>
    public Guid OwnerId { get; }

    /// <summary>The area's name, such as "Riverside 1".</summary>
    public string Name { get; }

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
    /// are kept; a removed area takes no new room or charge type, and its name stays taken (ADR-39).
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
    /// Add a room. Its name must be new in this area (case does not matter); the area holds only the rooms a command loaded, so the
    /// Application ring checks the name in the database (<see cref="RoomException.DuplicateRoomName"/>).
    /// </summary>
    /// <param name="name">The room's name, such as "Room 1".</param>
    /// <returns>The new room.</returns>
    public Room AddRoom(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        EnsureInUse();
        Room room = new Room(this, Guid.CreateVersion7(), name);
        _rooms.Add(room);
        return room;
    }

    /// <summary>Add a kind of money this area takes; its name must be new in this area (case does not matter).</summary>
    /// <param name="name">The name printed on invoices, such as "Rent" or "Electricity".</param>
    /// <param name="method">Metered, per person, per room or manual.</param>
    /// <param name="unitPrice">The price per unit, per person or per room, or a manual charge's default; null where the method allows none.</param>
    /// <param name="unit">The unit for a metered type, such as "kWh"; null for the others.</param>
    /// <returns>The new charge type.</returns>
    public ChargeType AddChargeType(string name, ChargeMethod method, decimal? unitPrice, string? unit = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        EnsureInUse();
        if (_chargeTypes.Exists(item => string.Equals(item.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvoiceException(InvoiceException.DuplicateChargeType);
        }

        ChargeType item = new ChargeType(Guid.CreateVersion7(), name, method, unitPrice, unit);
        _chargeTypes.Add(item);
        return item;
    }

    /// <summary>
    /// Remove a kind of money the area no longer takes, the defaults included. No meter may measure it and no charge of it may wait on
    /// a tab or a draft; the area holds only the rooms a command loaded, so the Application ring checks the others in the database.
    /// Issued and cancelled charges keep its name and id; rooms' own prices for it are no longer used (ADR-39).
    /// </summary>
    /// <param name="chargeTypeId">The charge type.</param>
    public void RemoveChargeType(Guid chargeTypeId)
    {
        ChargeType type = GetChargeType(chargeTypeId);
        if (_rooms.Exists(room => room.Uses(type.Id)))
        {
            throw new InvoiceException(InvoiceException.ChargeTypeInUse, $"{type.Name} is still used by a meter or a charge waiting to be issued.");
        }

        _chargeTypes.Remove(type);
    }

    private void EnsureInUse()
    {
        if (RemovedOn is not null)
        {
            throw new RoomException(RoomException.AreaRemoved, $"{Name} was removed on {RemovedOn}.");
        }
    }

    // a type by name, case ignored, as names are unique that way
    internal ChargeType? FindChargeType(string name) =>
        _chargeTypes.Find(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));

    internal ChargeType GetChargeType(Guid chargeTypeId) =>
        _chargeTypes.Find(item => item.Id == chargeTypeId) ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound);
}
