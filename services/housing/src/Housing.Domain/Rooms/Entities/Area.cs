namespace Housing.Domain.Rooms.Entities;

/// <summary>A rental area (khu trọ) that belongs to one owner, with its rooms. Every change to its rooms goes through the area or the room (ADR-12).</summary>
public sealed class Area
{
    private readonly List<Room> _rooms = [];
    private readonly List<ChargeType> _chargeTypes = [];
    private readonly List<Meter> _meters = [];

    /// <summary>Create an area with no rooms yet.</summary>
    /// <param name="id">The area's id.</param>
    /// <param name="ownerId">The owner it belongs to.</param>
    /// <param name="name">The name, unique among the owner's areas, such as "An Tây 1".</param>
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
    }

    /// <summary>The area's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The owner this area belongs to.</summary>
    public Guid OwnerId { get; }

    /// <summary>The area's name, such as "An Tây 1".</summary>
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

    /// <summary>Every meter of this area, in use or retired, in the order they were added.</summary>
    public IReadOnlyList<Meter> Meters => _meters.AsReadOnly();

    /// <summary>The rooms a command loaded (not always all of them), in the order they were added.</summary>
    public IReadOnlyList<Room> Rooms => _rooms.AsReadOnly();

    /// <summary>
    /// Add a room. Its name must be new in this area (case does not matter); the area holds only the rooms a command loaded, so the
    /// Application ring checks the name in the database (<see cref="RoomException.DuplicateRoomName"/>).
    /// </summary>
    /// <param name="name">The room's name, such as "Phòng 1".</param>
    /// <returns>The new room.</returns>
    public Room AddRoom(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Room room = new Room(this, Guid.CreateVersion7(), name);
        _rooms.Add(room);
        return room;
    }

    /// <summary>Add a kind of money this area takes; its name must be new in this area (case does not matter).</summary>
    /// <param name="name">The name printed on invoices, such as "Tiền phòng" or "Điện".</param>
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

    /// <summary>Install a meter for a metered charge type; attach it to one room, or to several for a shared meter.</summary>
    /// <param name="chargeTypeId">The metered item it measures.</param>
    /// <param name="installedOn">The day it was installed; its first reading.</param>
    /// <param name="startValue">The number on the meter when installed.</param>
    /// <param name="splitMode">How usage is split if several rooms share it.</param>
    /// <returns>The new meter.</returns>
    public Meter AddMeter(Guid chargeTypeId, DateOnly installedOn, int startValue, SplitMode splitMode = SplitMode.Equal)
    {
        ChargeType item = GetChargeType(chargeTypeId);
        if (item.Method != ChargeMethod.Metered)
        {
            throw new InvoiceException(InvoiceException.ChargeTypeNotMetered);
        }

        Meter meter = new Meter(Guid.CreateVersion7(), chargeTypeId, installedOn, startValue, splitMode);
        _meters.Add(meter);
        return meter;
    }

    /// <summary>
    /// Replace a meter: retire the old one with its final reading, install a new one, and point every room that used the old one to it
    /// (ADR-13). The Application ring loads those rooms first, since the area holds only the rooms a command loaded.
    /// </summary>
    /// <param name="oldMeterId">The meter being taken out.</param>
    /// <param name="replacedOn">The day of the swap.</param>
    /// <param name="oldFinalValue">The last number on the old meter.</param>
    /// <param name="newStartValue">The first number on the new meter.</param>
    /// <returns>The new meter.</returns>
    public Meter ReplaceMeter(Guid oldMeterId, DateOnly replacedOn, int oldFinalValue, int newStartValue)
    {
        Meter oldMeter = _meters.Find(meter => meter.Id == oldMeterId)
            ?? throw new InvoiceException(InvoiceException.MeterNotFound, meterIds: [oldMeterId]);
        oldMeter.Retire(replacedOn, oldFinalValue);
        Meter newMeter = AddMeter(oldMeter.ChargeTypeId, replacedOn, newStartValue, oldMeter.SplitMode);
        foreach (Room? room in _rooms.Where(room => room.CurrentMeter(oldMeter.ChargeTypeId) == oldMeter))
        {
            room.AttachMeter(newMeter);
        }

        return newMeter;
    }

    internal ChargeType GetChargeType(Guid chargeTypeId) =>
        _chargeTypes.Find(item => item.Id == chargeTypeId) ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound);
}
