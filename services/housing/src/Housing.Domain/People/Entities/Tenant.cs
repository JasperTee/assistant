namespace Housing.Domain.People.Entities;

/// <summary>A person who rents a room or lives in one. A person on a lease needs a phone number; other residents do not (ADR-12).</summary>
/// <param name="id">The tenant's id.</param>
/// <param name="name">The tenant's full name.</param>
public sealed class Tenant(Guid id, string name) : Person(id, name)
{
    /// <summary>The room this person lives in now, or null if none.</summary>
    public Guid? RoomId { get; private set; }

    /// <summary>Start living in a room; a person lives in one room at a time, in any area (ADR-20).</summary>
    /// <param name="room">The room.</param>
    public void MoveIn(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (RoomId is not null)
        {
            throw new RoomException(RoomException.ResidentLivesElsewhere, $"{Name} already lives in another room.");
        }

        room.AddResident(this);
        RoomId = room.Id;
    }

    /// <summary>Stop living in the room.</summary>
    /// <param name="room">The room this person lives in.</param>
    public void MoveOut(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (RoomId != room.Id)
        {
            throw new RoomException(RoomException.ResidentNotFound);
        }

        room.RemoveResident(this);
        RoomId = null;
    }
}
