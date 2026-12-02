namespace Housing.Domain.Rooms.Entities;

/// <summary>A rental area that belongs to one owner, with its rooms. Every change to its rooms goes through the area or the room (ADR-12).</summary>
public sealed class Area
{
    private readonly List<Room> _rooms = [];
    private readonly List<ChargeType> _chargeTypes = [];

    /// <summary>
    /// Create an area with no rooms yet. It starts with the default charge types (ADR-27): "Rent" (per room; each room's price comes
    /// from its lease), "Deposit" (manual; each room's amount comes from its lease), "Paperwork" and "Late payment" (manual, no price).
    /// The app shows these names in the owner's language.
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
        RentTypeId = AddChargeType("Rent", ChargeMethod.PerRoom, unitPrice: null).Id;
        DepositTypeId = AddChargeType("Deposit", ChargeMethod.Manual, unitPrice: null).Id;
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

    /// <summary>The area's "Rent" charge type: signing a lease sets a room's price for it (ADR-36).</summary>
    public Guid RentTypeId { get; }

    /// <summary>The area's "Deposit" charge type: signing a lease sets a room's amount for it (ADR-36).</summary>
    public Guid DepositTypeId { get; }

    /// <summary>The kinds of money this area takes, in the order they were added.</summary>
    public IReadOnlyList<ChargeType> ChargeTypes => _chargeTypes.AsReadOnly();

    /// <summary>The rooms a command loaded (not always all of them), in the order they were added.</summary>
    public IReadOnlyList<Room> Rooms => _rooms.AsReadOnly();

    /// <summary>
    /// Add a room. Its name must be new in this area (case does not matter); the area holds only the rooms a command loaded, so the
    /// Application ring checks the name in the database (<see cref="RoomException.DuplicateRoomName"/>).
    /// </summary>
    /// <param name="name">The room's name, such as "Room 1".</param>
    /// <returns>The new room.</returns>
    public Room AddRoom(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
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
        if (_chargeTypes.Exists(item => string.Equals(item.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvoiceException(InvoiceException.DuplicateChargeType);
        }

        ChargeType item = new ChargeType(Guid.CreateVersion7(), name, method, unitPrice, unit);
        _chargeTypes.Add(item);
        return item;
    }

    internal ChargeType GetChargeType(Guid chargeTypeId) =>
        _chargeTypes.Find(item => item.Id == chargeTypeId) ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound);
}
