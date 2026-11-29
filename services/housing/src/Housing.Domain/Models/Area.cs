namespace Housing.Domain.Models;

/// <summary>A rental area (khu trọ) that belongs to one owner, with its rooms. Every change to its rooms goes through the area or the room (ADR-12).</summary>
public sealed class Area
{
    private readonly List<Room> _rooms = [];

    /// <summary>Create an area with no rooms yet.</summary>
    /// <param name="id">The area's id.</param>
    /// <param name="ownerId">The owner it belongs to.</param>
    /// <param name="name">The name, unique among the owner's areas, such as "An Tây 1".</param>
    /// <param name="address">The street address; stored, not printed on invoices.</param>
    public Area(Id<Area> id, Id<Owner> ownerId, string name, string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        Id = id;
        OwnerId = ownerId;
        Name = name.Trim();
        Address = address.Trim();
    }

    /// <summary>The area's id; never shown to users.</summary>
    public Id<Area> Id { get; }

    /// <summary>The owner this area belongs to.</summary>
    public Id<Owner> OwnerId { get; }

    /// <summary>The area's name, such as "An Tây 1".</summary>
    public string Name { get; }

    /// <summary>The street address.</summary>
    public string Address { get; }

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
            throw new InvalidOperationException($"{Name} already has a room named {name.Trim()}.");
        }

        var room = new Room(Id<Room>.New(), name);
        _rooms.Add(room);
        return room;
    }

    /// <summary>Find a room by name (case does not matter).</summary>
    /// <param name="name">The room's name.</param>
    /// <returns>The room, or null if there is none with that name.</returns>
    public Room? FindRoom(string name) =>
        _rooms.Find(room => string.Equals(room.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The room this person lives in, if any; a person lives in only one room (ADR-12).</summary>
    /// <param name="tenantId">The person's id.</param>
    /// <returns>The room, or null.</returns>
    public Room? RoomOfResident(Id<Tenant> tenantId) => _rooms.Find(room => room.HasResident(tenantId));

    /// <summary>Move a person into a room; they must not live in another room of this area.</summary>
    /// <param name="room">The room, which must belong to this area.</param>
    /// <param name="tenant">The person moving in.</param>
    public void MoveIn(Room room, Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(tenant);
        if (!_rooms.Contains(room))
        {
            throw new ArgumentException($"{room.Name} is not in {Name}.", nameof(room));
        }

        if (RoomOfResident(tenant.Id) is { } current)
        {
            throw new InvalidOperationException($"{tenant.Name} already lives in {current.Name}.");
        }

        room.AddResident(tenant);
    }
}
