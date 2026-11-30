namespace Housing.Domain.People.Entities;

/// <summary>A landlord. Every area belongs to one owner, and each owner sees only their own data (ADR-11).</summary>
public sealed class Owner : Person
{
    /// <summary>Create an owner with their first contact detail, which must be a phone; more can be added later.</summary>
    /// <param name="id">The owner's id.</param>
    /// <param name="name">The owner's full name.</param>
    /// <param name="contact">The owner's contact detail of kind phone.</param>
    public Owner(Guid id, string name, ContactDetail contact)
        : base(id, name)
    {
        ArgumentNullException.ThrowIfNull(contact);
        if (contact.Kind != ContactKind.Phone)
        {
            throw new PersonException(PersonException.OwnerNeedsPhone);
        }

        AddDocument(contact);
    }

    // for EF Core, which loads the documents
    private Owner(Guid id, string name)
        : base(id, name)
    {
    }

    /// <summary>
    /// Sign a lease for a room with one or more tenants (ADR-20). The lease is kept by this owner and by every tenant on it, and points to
    /// the room. The rules about the room's other leases (one in force at a time, none starting before the last one ended) are checked by
    /// the Application ring against the database, since the room does not hold its leases (ADR-32).
    /// </summary>
    /// <param name="room">The room let.</param>
    /// <param name="tenants">The people renting it; each needs a contact detail of kind phone. They may not live there.</param>
    /// <param name="lease">The contract, copied from the paper.</param>
    public void SignLease(Room room, IReadOnlyList<Tenant> tenants, Lease lease)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(tenants);
        ArgumentNullException.ThrowIfNull(lease);
        if (tenants.Count == 0)
        {
            throw new ArgumentException("A lease needs at least one tenant.", nameof(tenants));
        }

        if (tenants.Any(tenant => !tenant.Documents.OfType<ContactDetail>().Any(contact => contact.Kind == ContactKind.Phone)))
        {
            throw new RoomException(RoomException.HolderNeedsPhone);
        }

        lease.LetRoom(room.Id);
        AddDocument(lease);
        foreach (Person tenant in tenants)
        {
            tenant.AddDocument(lease);
        }
    }
}
