namespace Housing.Domain.Models;

/// <summary>A room for rent. It owns its leases and its list of current residents; both change only through its methods (ADR-12).</summary>
public sealed class Room
{
    private readonly Area _area;
    private readonly List<Lease> _leases = [];
    private readonly List<Tenant> _residents = [];
    private readonly List<Meter> _meterHistory = [];
    private readonly Dictionary<Id<ChargeItem>, decimal> _exemptions = [];
    private readonly List<ExtraCharge> _extraCharges = [];

    internal Room(Area area, Id<Room> id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _area = area;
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

    /// <summary>The meters in use for this room, one per metered item.</summary>
    public IReadOnlyList<Meter> Meters =>
        _meterHistory.GroupBy(meter => meter.ChargeItemId).Select(group => group.Last()).Where(meter => meter.IsInUse).ToList();

    /// <summary>Exemptions by charge item, in percent: 100 means the room does not pay that item.</summary>
    public IReadOnlyDictionary<Id<ChargeItem>, decimal> Exemptions => _exemptions.AsReadOnly();

    /// <summary>Every one-off extra added to this room, oldest first.</summary>
    public IReadOnlyList<ExtraCharge> ExtraCharges => _extraCharges.AsReadOnly();

    /// <summary>The lease in force, or null if the room is not let.</summary>
    public Lease? CurrentLease => _leases.Find(lease => lease.IsActive);

    /// <summary>Sign a lease for this room; it must not have one in force.</summary>
    /// <param name="holder">The person named on the contract; needs a phone number.</param>
    /// <param name="startOn">The first day.</param>
    /// <param name="contractEndOn">The end date in the contract.</param>
    /// <param name="monthlyRentVnd">The monthly rent in VND.</param>
    /// <param name="depositVnd">The deposit in VND.</param>
    /// <param name="contractDocumentId">The signed contract PDF, if uploaded.</param>
    /// <param name="firstInvoice">Overrides the area's first-invoice setting for this lease, if given.</param>
    /// <returns>The new lease.</returns>
    public Lease SignLease(
        Tenant holder,
        DateOnly startOn,
        DateOnly contractEndOn,
        decimal monthlyRentVnd,
        decimal depositVnd,
        Guid? contractDocumentId = null,
        FirstInvoice? firstInvoice = null)
    {
        if (CurrentLease is not null)
        {
            throw new InvalidOperationException($"{Name} already has a lease in force.");
        }

        if (_leases.Count > 0 && startOn < _leases[^1].EndedOn)
        {
            throw new ArgumentOutOfRangeException(nameof(startOn), startOn, $"{Name}: a new lease cannot start before the last one ended.");
        }

        var lease = new Lease(Id<Lease>.New(), holder, startOn, contractEndOn, monthlyRentVnd, depositVnd, contractDocumentId, firstInvoice);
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

    /// <summary>A person starts living here; they must not live in another room of this area (ADR-12).</summary>
    /// <param name="tenant">The new resident.</param>
    public void MoveIn(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (_area.Rooms.FirstOrDefault(room => room._residents.Exists(resident => resident.Id == tenant.Id)) is { } current)
        {
            throw new InvalidOperationException($"{tenant.Name} already lives in {current.Name}.");
        }

        _residents.Add(tenant);
    }

    /// <summary>A person stops living here.</summary>
    /// <param name="tenantId">The resident's id.</param>
    public void MoveOut(Id<Tenant> tenantId)
    {
        if (_residents.RemoveAll(resident => resident.Id == tenantId) == 0)
        {
            throw new InvalidOperationException($"That person does not live in {Name}.");
        }
    }

    /// <summary>Point this room to a meter for its item; it replaces the room's earlier meter for that item. A shared meter is attached to each of its rooms.</summary>
    /// <param name="meter">A meter in use in this room's area.</param>
    public void AttachMeter(Meter meter)
    {
        ArgumentNullException.ThrowIfNull(meter);
        if (!_area.Meters.Contains(meter))
        {
            throw new ArgumentException($"That meter is not in {_area.Name}.", nameof(meter));
        }

        if (!meter.IsInUse)
        {
            throw new InvalidOperationException("A retired meter cannot be attached.");
        }

        if (CurrentMeter(meter.ChargeItemId) == meter)
        {
            return;
        }

        _meterHistory.Add(meter);
    }

    internal Meter? CurrentMeter(Id<ChargeItem> chargeItemId) => _meterHistory.LastOrDefault(meter => meter.ChargeItemId == chargeItemId);

    // every meter this room has used for the item, oldest first, retired ones included
    internal IEnumerable<Meter> MeterHistory(Id<ChargeItem> chargeItemId) =>
        _meterHistory.Where(meter => meter.ChargeItemId == chargeItemId).Distinct();

    /// <summary>Exempt this room from a charge item, fully (100) or partly; 0 removes the exemption.</summary>
    /// <param name="chargeItemId">The charge item.</param>
    /// <param name="percent">0 to 100.</param>
    public void Exempt(Id<ChargeItem> chargeItemId, decimal percent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(percent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100m);
        _area.GetChargeItem(chargeItemId);
        if (percent == 0m)
        {
            _exemptions.Remove(chargeItemId);
            return;
        }

        _exemptions[chargeItemId] = percent;
    }

    /// <summary>Add a one-off charge (a late penalty, a repair); it goes onto the room's next invoice. Code multiplies, never the LLM.</summary>
    /// <param name="description">What it is for, printed on the invoice.</param>
    /// <param name="quantity">How many (days, items); more than 0.</param>
    /// <param name="unitPriceVnd">The price of one, in VND.</param>
    /// <param name="addedOn">The day it was added.</param>
    /// <returns>The new extra.</returns>
    public ExtraCharge AddExtraCharge(string description, decimal quantity, decimal unitPriceVnd, DateOnly addedOn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfNegative(unitPriceVnd);
        var extra = new ExtraCharge(Id<ExtraCharge>.New(), description.Trim(), quantity, unitPriceVnd, addedOn);
        _extraCharges.Add(extra);
        return extra;
    }

    internal decimal ExemptionPercent(Id<ChargeItem> chargeItemId) => _exemptions.GetValueOrDefault(chargeItemId);
}
