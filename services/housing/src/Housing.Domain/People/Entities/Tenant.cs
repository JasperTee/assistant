namespace Housing.Domain.People.Entities;

/// <summary>A person who rents a room or lives in one. A person on a lease needs a phone number; other residents do not (ADR-12).</summary>
public sealed class Tenant : Person
{
    /// <summary>Create a tenant who lives nowhere yet.</summary>
    /// <param name="id">The tenant's id.</param>
    /// <param name="lastName">The tenant's family name.</param>
    /// <param name="firstName">The tenant's given name with any middle name.</param>
    public Tenant(Guid id, string lastName, string firstName)
        : base(id, lastName, firstName)
    {
    }

    /// <summary>The room this person lives in now, or null if none.</summary>
    public Guid? RoomId { get; private set; }

    /// <summary>Start living in a room; a person lives in one room at a time, in any area (ADR-20).</summary>
    /// <param name="room">The room.</param>
    public void MoveIn(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        if (RoomId is not null)
        {
            throw new RoomException(RoomException.ResidentLivesElsewhere, $"{LastName} {FirstName} already lives in another room.");
        }

        room.AddResident(this);
        RoomId = room.Id;
    }

    /// <summary>
    /// Remove a tenant added by mistake or no longer needed (ADR-39): they may not live in a room or be on a lease in force. Their
    /// ID card, registration and contact details go with them; the leases they signed stay with the owner.
    /// </summary>
    /// <returns>The documents that go with them.</returns>
    public IReadOnlyList<Document> Remove()
    {
        if (RoomId is not null)
        {
            throw new PersonException(PersonException.TenantLivesInRoom);
        }

        if (Documents.OfType<Lease>().Any(lease => lease.IsActive))
        {
            throw new PersonException(PersonException.TenantOnLeaseInForce);
        }

        return LetGoOfDocuments();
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
