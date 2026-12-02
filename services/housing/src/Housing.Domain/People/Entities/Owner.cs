namespace Housing.Domain.People.Entities;

/// <summary>An owner: the person who lets rooms. Every area belongs to one owner, and each owner sees only their own data (ADR-11).</summary>
public sealed class Owner : Person
{
    /// <summary>Create an owner with their first contact detail, which must be a phone; more can be added later.</summary>
    /// <param name="id">The owner's id.</param>
    /// <param name="lastName">The owner's family name.</param>
    /// <param name="firstName">The owner's given name with any middle name.</param>
    /// <param name="contact">The owner's contact detail of kind phone.</param>
    public Owner(Guid id, string lastName, string firstName, ContactDetail contact)
        : base(id, lastName, firstName)
    {
        ArgumentNullException.ThrowIfNull(contact);
        if (contact.Kind != ContactKind.Phone)
        {
            throw new PersonException(PersonException.OwnerNeedsPhone);
        }

        AddDocument(contact);
    }

    // for EF Core, which loads the documents
    private Owner(Guid id, string lastName, string firstName)
        : base(id, lastName, firstName)
    {
    }

    /// <summary>
    /// Remove the owner, once they have no area and no tenant; the Application ring checks both in the database
    /// (<see cref="PersonException.OwnerHasData"/>). Their contact details go with them (ADR-39).
    /// </summary>
    /// <returns>The documents that go with them.</returns>
    public IReadOnlyList<Document> Remove() => LetGoOfDocuments();

    /// <inheritdoc/>
    protected override void EnsureNoPhoneNeeded() => throw new PersonException(PersonException.OwnerNeedsPhone);

    /// <summary>
    /// Sign a lease for a room with one or more tenants (ADR-20). The lease is kept by this owner and by every tenant on it, and points to
    /// the room; the room's own prices for the given rent and deposit types become the lease's (ADR-38). The rules about the room's other leases (one in force at a time, none starting before the last one ended) are checked by
    /// the Application ring against the database, since the room does not hold its leases (ADR-32).
    /// </summary>
    /// <param name="room">The room let.</param>
    /// <param name="tenants">The people renting it; each needs a contact detail of kind phone. They may not live there.</param>
    /// <param name="lease">The contract, copied from the paper.</param>
    /// <param name="rentTypeId">The area's per-room charge type the lease's monthly rent goes to, such as "Rent".</param>
    /// <param name="depositTypeId">The area's charge type the lease's deposit goes to, such as "Deposit".</param>
    public void SignLease(Room room, IReadOnlyList<Tenant> tenants, Lease lease, Guid rentTypeId, Guid depositTypeId)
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

        room.EnsureInUse();
        room.SetPrice(rentTypeId, lease.MonthlyRent);
        room.SetPrice(depositTypeId, lease.Deposit);
        lease.LetRoom(room.Id);
        AddDocument(lease);
        foreach (Person tenant in tenants)
        {
            tenant.AddDocument(lease);
        }
    }
}
