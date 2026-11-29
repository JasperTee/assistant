namespace Housing.Domain.Models;

/// <summary>A room for rent. It owns its leases and its list of current residents; both change only through its methods (ADR-12).</summary>
public sealed class Room
{
    private readonly List<Lease> _leases = [];
    private readonly List<Tenant> _residents = [];

    internal Room(Id<Room> id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name.Trim();
    }

    /// <summary>The room's id; never shown to users.</summary>
    public Id<Room> Id { get; }

    /// <summary>The room's name, printed on invoices; unique within its area.</summary>
    public string Name { get; }

    /// <summary>Every lease of this room, oldest first.</summary>
    public IReadOnlyList<Lease> Leases => _leases.AsReadOnly();

    /// <summary>The people living here now.</summary>
    public IReadOnlyList<Tenant> Residents => _residents.AsReadOnly();

    /// <summary>The lease in force, or null if the room is not let.</summary>
    public Lease? CurrentLease => _leases.Find(lease => lease.IsActive);

    /// <summary>Sign a lease for this room; it must not have one in force.</summary>
    /// <param name="holder">The person named on the contract; needs a phone number.</param>
    /// <param name="startOn">The first day.</param>
    /// <param name="contractEndOn">The end date in the contract.</param>
    /// <param name="monthlyRentVnd">The monthly rent in VND.</param>
    /// <param name="depositVnd">The deposit in VND.</param>
    /// <param name="contractDocumentId">The signed contract PDF, if uploaded.</param>
    /// <returns>The new lease.</returns>
    public Lease SignLease(
        Tenant holder,
        DateOnly startOn,
        DateOnly contractEndOn,
        decimal monthlyRentVnd,
        decimal depositVnd,
        Guid? contractDocumentId = null)
    {
        if (CurrentLease is not null)
        {
            throw new InvalidOperationException($"{Name} already has a lease in force.");
        }

        if (_leases.Count > 0 && startOn < _leases[^1].EndedOn)
        {
            throw new ArgumentOutOfRangeException(nameof(startOn), startOn, $"{Name}: a new lease cannot start before the last one ended.");
        }

        var lease = new Lease(Id<Lease>.New(), holder, startOn, contractEndOn, monthlyRentVnd, depositVnd, contractDocumentId);
        _leases.Add(lease);
        return lease;
    }

    /// <summary>End the lease in force, for a move-out or before a renewal.</summary>
    /// <param name="endedOn">The last day of the lease.</param>
    public void EndLease(DateOnly endedOn)
    {
        var lease = CurrentLease ?? throw new InvalidOperationException($"{Name} has no lease in force.");
        lease.End(endedOn);
    }

    // only through Area.MoveIn, which checks the person does not live in another room
    internal void AddResident(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (_residents.Exists(resident => resident.Id == tenant.Id))
        {
            throw new InvalidOperationException($"{tenant.Name} already lives in {Name}.");
        }

        _residents.Add(tenant);
    }

    /// <summary>A person stops living here.</summary>
    /// <param name="tenantId">The resident's id.</param>
    public void RemoveResident(Id<Tenant> tenantId)
    {
        if (_residents.RemoveAll(resident => resident.Id == tenantId) == 0)
        {
            throw new InvalidOperationException($"That person does not live in {Name}.");
        }
    }

    /// <summary>True if this person lives here now.</summary>
    /// <param name="tenantId">The person's id.</param>
    /// <returns>Whether they are a current resident.</returns>
    public bool HasResident(Id<Tenant> tenantId) => _residents.Exists(resident => resident.Id == tenantId);
}
