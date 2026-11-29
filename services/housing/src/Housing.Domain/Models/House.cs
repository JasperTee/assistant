namespace Housing.Domain.Models;

/// <summary>A house the owner rents out room by room. Every change to its rooms goes through the house (ADR-10).</summary>
public sealed class House
{
    private readonly List<Room> _rooms = [];

    /// <summary>Create a house with no rooms yet.</summary>
    /// <param name="id">The house's id.</param>
    /// <param name="name">A display name, such as the street address.</param>
    /// <param name="owner">The owner of the house.</param>
    public House(Guid id, string name, Owner owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(owner);
        Id = id;
        Name = name;
        Owner = owner;
    }

    /// <summary>The house's id.</summary>
    public Guid Id { get; }

    /// <summary>A display name, such as the street address.</summary>
    public string Name { get; }

    /// <summary>The owner of the house.</summary>
    public Owner Owner { get; }

    /// <summary>The rooms, in the order they were added.</summary>
    public IReadOnlyList<Room> Rooms => _rooms.AsReadOnly();

    /// <summary>Add a room; its id must be new in this house.</summary>
    /// <param name="roomId">The short id, such as "P1".</param>
    /// <param name="name">The display name, such as "Phòng 1".</param>
    /// <returns>The new room.</returns>
    public Room AddRoom(string roomId, string name)
    {
        if (_rooms.Exists(room => room.Id == roomId))
        {
            throw new InvalidOperationException($"Room {roomId} already exists.");
        }

        var room = new Room(roomId, name);
        _rooms.Add(room);
        return room;
    }

    /// <summary>A tenant moves into an empty room; the meter is read the same day and their usage starts there.</summary>
    /// <param name="roomId">The room.</param>
    /// <param name="tenant">The new tenant.</param>
    /// <param name="on">The move-in day.</param>
    /// <param name="meterValue">The meter reading on the move-in day.</param>
    /// <param name="monthlyRentVnd">The monthly rent in the contract, in VND.</param>
    /// <param name="depositVnd">The deposit paid, in VND.</param>
    /// <param name="contractDocumentId">The signed contract PDF, if already uploaded.</param>
    /// <returns>The new lease.</returns>
    public Lease MoveIn(
        string roomId,
        Tenant tenant,
        DateOnly on,
        int meterValue,
        decimal monthlyRentVnd,
        decimal depositVnd,
        Guid? contractDocumentId = null) =>
        GetRoom(roomId).MoveIn(tenant, on, meterValue, monthlyRentVnd, depositVnd, contractDocumentId);

    /// <summary>The tenant moves out; the meter is read the same day and they pay up to that reading at once (ADR-09).</summary>
    /// <param name="roomId">The room.</param>
    /// <param name="on">The move-out day.</param>
    /// <param name="meterValue">The meter reading on the move-out day.</param>
    /// <param name="pricePerKwhVnd">The price in VND per kWh.</param>
    /// <returns>The leaving tenant's last electricity charge.</returns>
    public ElectricityCharge MoveOut(string roomId, DateOnly on, int meterValue, decimal pricePerKwhVnd) =>
        GetRoom(roomId).MoveOut(on, meterValue, pricePerKwhVnd);

    /// <summary>Record a room's regular end-of-month reading.</summary>
    /// <param name="roomId">The room.</param>
    /// <param name="on">The day the meter was read.</param>
    /// <param name="meterValue">The number on the meter.</param>
    public void RecordMonthlyReading(string roomId, DateOnly on, int meterValue) =>
        GetRoom(roomId).RecordMonthlyReading(on, meterValue);

    /// <summary>Work out every electricity charge whose end reading falls in the month, room by room.</summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <param name="pricePerKwhVnd">The price in VND per kWh.</param>
    /// <returns>The month's bill.</returns>
    public ElectricityBill CalculateMonthlyElectricity(int year, int month, decimal pricePerKwhVnd)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pricePerKwhVnd);
        var charges = _rooms
            .SelectMany(room => room.ChargesEndingIn(year, month, pricePerKwhVnd))
            .ToList();
        return new ElectricityBill(year, month, pricePerKwhVnd, charges);
    }

    private Room GetRoom(string roomId) =>
        _rooms.Find(room => room.Id == roomId) ?? throw new KeyNotFoundException($"Room {roomId} does not exist.");
}
