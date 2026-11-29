namespace Housing.Domain.Areas;

/// <summary>A rental area (khu trọ) that belongs to one owner, with its rooms. Every change to its rooms goes through the area or the room (ADR-12).</summary>
public sealed class Area
{
    private readonly List<Room> _rooms = [];
    private readonly List<ChargeItem> _chargeItems = [];
    private readonly List<Meter> _meters = [];

    /// <summary>Create an area with no rooms yet.</summary>
    /// <param name="id">The area's id.</param>
    /// <param name="ownerId">The owner it belongs to.</param>
    /// <param name="name">The name, unique among the owner's areas, such as "An Tây 1".</param>
    /// <param name="address">The street address; stored, not printed on invoices.</param>
    /// <param name="collectionDay">The day of the month rent is collected, 1 to 28.</param>
    /// <param name="rentTiming">Rent collected in advance or in arrears.</param>
    /// <param name="dueDays">Days after the invoice is issued before it is late.</param>
    /// <param name="firstInvoice">What happens to the first part-month; a lease can override it.</param>
    public Area(
        Guid id,
        Guid ownerId,
        string name,
        string address,
        int collectionDay,
        RentTiming rentTiming,
        int dueDays,
        FirstInvoice firstInvoice)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentOutOfRangeException.ThrowIfLessThan(collectionDay, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(collectionDay, 28);
        ArgumentOutOfRangeException.ThrowIfNegative(dueDays);
        CollectionDay = collectionDay;
        RentTiming = rentTiming;
        DueDays = dueDays;
        FirstInvoice = firstInvoice;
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

    /// <summary>The day of the month rent is collected, 1 to 28 (ADR-11).</summary>
    public int CollectionDay { get; }

    /// <summary>Rent collected at the start of the month (in advance) or after it (in arrears).</summary>
    public RentTiming RentTiming { get; }

    /// <summary>Days after the invoice is issued before it is late.</summary>
    public int DueDays { get; }

    /// <summary>What happens to the first part-month when a tenant moves in mid-month; a lease can override it.</summary>
    public FirstInvoice FirstInvoice { get; }

    /// <summary>The fees this area charges, in the order they were added.</summary>
    public IReadOnlyList<ChargeItem> ChargeItems => _chargeItems.AsReadOnly();

    /// <summary>Every meter of this area, in use or retired, in the order they were added.</summary>
    public IReadOnlyList<Meter> Meters => _meters.AsReadOnly();

    /// <summary>The rooms, in the order they were added.</summary>
    public IReadOnlyList<Room> Rooms => _rooms.AsReadOnly();

    /// <summary>Add a room; its name must be new in this area (case does not matter).</summary>
    /// <param name="name">The room's name, such as "Phòng 1".</param>
    /// <returns>The new room.</returns>
    public Room AddRoom(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (FindRoom(name) is not null)
        {
            throw new RoomException(HousingErrorCode.DuplicateRoomName, $"{Name} already has a room named {name.Trim()}.");
        }

        var room = new Room(this, Guid.CreateVersion7(), name);
        _rooms.Add(room);
        return room;
    }

    /// <summary>Find a room by name (case does not matter).</summary>
    /// <param name="name">The room's name.</param>
    /// <returns>The room, or null if there is none with that name.</returns>
    public Room? FindRoom(string name) =>
        _rooms.Find(room => string.Equals(room.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Add a fee this area charges; its name must be new in this area (case does not matter).</summary>
    /// <param name="name">The name printed on invoices, such as "Điện".</param>
    /// <param name="method">Metered, per person or per room.</param>
    /// <param name="unitPriceVnd">The price per unit, per person or per room, in VND.</param>
    /// <param name="unit">The unit for a metered item, such as "kWh"; null for the others.</param>
    /// <param name="prorateByDays">For per-person and per-room items: charge only the days lived in a part month.</param>
    /// <returns>The new charge item.</returns>
    public ChargeItem AddChargeItem(string name, ChargeMethod method, decimal unitPriceVnd, string? unit = null, bool prorateByDays = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_chargeItems.Exists(item => string.Equals(item.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvoiceException(HousingErrorCode.DuplicateChargeItem, $"{Name} already has a charge named {name.Trim()}.");
        }

        var item = new ChargeItem(Guid.CreateVersion7(), name, method, unitPriceVnd, unit, prorateByDays);
        _chargeItems.Add(item);
        return item;
    }

    /// <summary>Install a meter for a metered charge item; attach it to one room, or to several for a shared meter.</summary>
    /// <param name="chargeItemId">The metered item it measures.</param>
    /// <param name="installedOn">The day it was installed; its first reading.</param>
    /// <param name="startValue">The number on the meter when installed.</param>
    /// <param name="splitMode">How usage is split if several rooms share it.</param>
    /// <returns>The new meter.</returns>
    public Meter AddMeter(Guid chargeItemId, DateOnly installedOn, int startValue, SplitMode splitMode = SplitMode.Equal)
    {
        var item = GetChargeItem(chargeItemId);
        if (item.Method != ChargeMethod.Metered)
        {
            throw new InvoiceException(HousingErrorCode.ChargeNotMetered, $"{item.Name} is not metered, so it cannot have a meter.");
        }

        var meter = new Meter(Guid.CreateVersion7(), chargeItemId, installedOn, startValue, splitMode);
        _meters.Add(meter);
        return meter;
    }

    /// <summary>Replace a meter: retire the old one with its final reading, install a new one, and point every room that used the old one to it (ADR-13).</summary>
    /// <param name="oldMeterId">The meter being taken out.</param>
    /// <param name="replacedOn">The day of the swap.</param>
    /// <param name="oldFinalValue">The last number on the old meter.</param>
    /// <param name="newStartValue">The first number on the new meter.</param>
    /// <returns>The new meter.</returns>
    public Meter ReplaceMeter(Guid oldMeterId, DateOnly replacedOn, int oldFinalValue, int newStartValue)
    {
        var oldMeter = _meters.Find(meter => meter.Id == oldMeterId)
            ?? throw new InvoiceException(HousingErrorCode.MeterNotFound, $"That meter is not in {Name}.", [oldMeterId]);
        oldMeter.Retire(replacedOn, oldFinalValue);
        var newMeter = AddMeter(oldMeter.ChargeItemId, replacedOn, newStartValue, oldMeter.SplitMode);
        foreach (var room in _rooms.Where(room => room.CurrentMeter(oldMeter.ChargeItemId) == oldMeter))
        {
            room.AttachMeter(newMeter);
        }

        return newMeter;
    }

    internal ChargeItem GetChargeItem(Guid chargeItemId) =>
        _chargeItems.Find(item => item.Id == chargeItemId) ?? throw new InvoiceException(HousingErrorCode.ChargeItemNotFound, $"That charge item is not in {Name}.");
}
