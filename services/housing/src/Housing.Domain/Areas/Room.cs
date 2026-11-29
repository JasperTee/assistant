namespace Housing.Domain.Areas;

/// <summary>A room for rent. It owns its leases and its list of current residents; both change only through its methods (ADR-12).</summary>
public sealed class Room
{
    private readonly Area _area;
    private readonly List<Lease> _leases = [];
    private readonly List<Tenant> _residents = [];
    private readonly List<Meter> _meterHistory = [];
    private readonly Dictionary<Guid, decimal> _exemptions = [];
    private readonly List<ExtraCharge> _extraCharges = [];
    private readonly List<Invoice> _invoices = [];

    internal Room(Area area, Guid id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _area = area;
        Id = id;
        Name = name.Trim();
    }

    /// <summary>The room's id; never shown to users.</summary>
    public Guid Id { get; }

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
    public IReadOnlyDictionary<Guid, decimal> Exemptions => _exemptions.AsReadOnly();

    /// <summary>Every one-off extra added to this room, oldest first.</summary>
    public IReadOnlyList<ExtraCharge> ExtraCharges => _extraCharges.AsReadOnly();

    /// <summary>Every invoice of this room: drafts, issued and voided, oldest first.</summary>
    public IReadOnlyList<Invoice> Invoices => _invoices.AsReadOnly();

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
            throw new RoomException(HousingErrorCode.RoomAlreadyLet, $"{Name} already has a lease in force.");
        }

        if (_leases.Count > 0 && startOn < _leases[^1].EndedOn)
        {
            throw new RoomException(HousingErrorCode.LeaseStartsBeforeLastEnded, $"{Name}: a new lease cannot start before the last one ended on {_leases[^1].EndedOn}.");
        }

        var lease = new Lease(Guid.CreateVersion7(), holder, startOn, contractEndOn, monthlyRentVnd, depositVnd, contractDocumentId, firstInvoice);
        _leases.Add(lease);
        return lease;
    }

    /// <summary>End the lease in force, for a move-out or before a renewal.</summary>
    /// <param name="endedOn">The last day of the lease.</param>
    public void EndLease(DateOnly endedOn)
    {
        var lease = CurrentLease ?? throw new RoomException(HousingErrorCode.NoLeaseInForce, $"{Name} has no lease in force.");
        lease.End(endedOn);
    }

    /// <summary>A person starts living here; they must not live in another room of this area (ADR-12).</summary>
    /// <param name="tenant">The new resident.</param>
    public void MoveIn(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (_area.Rooms.FirstOrDefault(room => room._residents.Exists(resident => resident.Id == tenant.Id)) is { } current)
        {
            throw new RoomException(HousingErrorCode.ResidentLivesElsewhere, $"{tenant.Name} already lives in {current.Name}.");
        }

        _residents.Add(tenant);
    }

    /// <summary>A person stops living here.</summary>
    /// <param name="tenantId">The resident's id.</param>
    public void MoveOut(Guid tenantId)
    {
        if (_residents.RemoveAll(resident => resident.Id == tenantId) == 0)
        {
            throw new RoomException(HousingErrorCode.ResidentNotFound, $"That person does not live in {Name}.");
        }
    }

    /// <summary>Point this room to a meter for its item; it replaces the room's earlier meter for that item. A shared meter is attached to each of its rooms.</summary>
    /// <param name="meter">A meter in use in this room's area.</param>
    public void AttachMeter(Meter meter)
    {
        ArgumentNullException.ThrowIfNull(meter);
        if (!_area.Meters.Contains(meter))
        {
            throw new InvoiceException(HousingErrorCode.MeterNotFound, $"That meter is not in {_area.Name}.", [meter.Id]);
        }

        if (!meter.IsInUse)
        {
            throw new InvoiceException(HousingErrorCode.MeterRetired, $"A retired meter cannot be attached to {Name}.", [meter.Id]);
        }

        if (CurrentMeter(meter.ChargeItemId) == meter)
        {
            return;
        }

        _meterHistory.Add(meter);
    }

    internal Meter? CurrentMeter(Guid chargeItemId) => _meterHistory.LastOrDefault(meter => meter.ChargeItemId == chargeItemId);

    // every meter this room has used for the item, oldest first, retired ones included
    internal IEnumerable<Meter> MeterHistory(Guid chargeItemId) =>
        _meterHistory.Where(meter => meter.ChargeItemId == chargeItemId).Distinct();

    /// <summary>Exempt this room from a charge item, fully (100) or partly; 0 removes the exemption.</summary>
    /// <param name="chargeItemId">The charge item.</param>
    /// <param name="percent">0 to 100.</param>
    public void Exempt(Guid chargeItemId, decimal percent)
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
        var extra = new ExtraCharge(Guid.CreateVersion7(), description.Trim(), quantity, unitPriceVnd, addedOn);
        _extraCharges.Add(extra);
        return extra;
    }

    internal decimal ExemptionPercent(Guid chargeItemId) => _exemptions.GetValueOrDefault(chargeItemId);

    /// <summary>
    /// Make a draft invoice for a lease and a rent month (ADR-11, ADR-13): rent and monthly charges for every month up to this one
    /// that is not fully billed yet (a refund line after a move-out in a month already billed), metered usage since the last
    /// issued invoice, and extras not yet issued. A new draft for the same lease and month replaces the old draft.
    /// </summary>
    /// <param name="lease">A lease of this room.</param>
    /// <param name="year">The year of the rent month.</param>
    /// <param name="month">The rent month, 1 to 12.</param>
    /// <returns>The draft invoice.</returns>
    /// <exception cref="InvoiceException">A meter of this room has no reading since the last invoice (<see cref="HousingErrorCode.MissingReading"/>).</exception>
    public Invoice CreateInvoice(Lease lease, int year, int month)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (!_leases.Contains(lease))
        {
            throw new InvoiceException(HousingErrorCode.LeaseNotForRoom, $"That lease is not for {Name}.");
        }

        var target = new DateOnly(year, month, 1);
        var startMonth = FirstOfMonth(lease.StartOn);
        if (target < startMonth)
        {
            throw new InvoiceException(HousingErrorCode.MonthOutsideLease, $"The lease of {lease.Holder.Name} starts after {month}/{year}.");
        }

        if (lease.EndedOn is { } endedOn && target > FirstOfMonth(endedOn))
        {
            throw new InvoiceException(HousingErrorCode.MonthOutsideLease, $"The lease of {lease.Holder.Name} ended before {month}/{year}.");
        }

        var issued = _invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).ToList();
        var billed = issued.Where(invoice => invoice.LeaseId == lease.Id).SelectMany(invoice => invoice.Lines).ToList();

        var lines = new List<InvoiceLine>();
        for (var current = startMonth; current <= target; current = current.AddMonths(1))
        {
            lines.AddRange(MonthlyLines(lease, current, billed));
        }

        // the first in-advance invoice is made at move-in, before any usage can be read
        var meterRequired = !(_area.RentTiming == RentTiming.InAdvance && target == startMonth && billed.Count == 0);
        lines.AddRange(MeteredLines(lease, billed, meterRequired));

        var issuedExtraIds = issued.SelectMany(invoice => invoice.Lines).Select(line => line.ExtraChargeId).ToHashSet();
        lines.AddRange(_extraCharges
            .Where(extra => !issuedExtraIds.Contains(extra.Id))
            .Select(extra => new InvoiceLine(
                LineKind.Extra, extra.Description, null, extra.Id, null, null, extra.Quantity, null, extra.UnitPriceVnd, extra.AmountVnd, [])));

        _invoices.RemoveAll(invoice =>
            invoice.Status == InvoiceStatus.Draft && invoice.LeaseId == lease.Id && invoice.Year == year && invoice.Month == month);
        var draft = new Invoice(Guid.CreateVersion7(), Id, lease.Id, year, month, _area.DueDays, lines);
        _invoices.Add(draft);
        return draft;
    }

    private IEnumerable<InvoiceLine> MonthlyLines(Lease lease, DateOnly month, List<InvoiceLine> billed)
    {
        var livedDays = DaysLived(lease, month);
        var rent = MonthlyLine(LineKind.Rent, null, month, livedDays, 1, lease.MonthlyRentVnd, prorate: true, 0m, billed);
        if (rent is not null)
        {
            yield return rent;
        }

        foreach (var item in _area.ChargeItems.Where(item => item.Method != ChargeMethod.Metered))
        {
            var quantity = item.Method == ChargeMethod.PerPerson ? _residents.Count : 1;
            var line = MonthlyLine(
                LineKind.Charge, item, month, livedDays, quantity, item.UnitPriceVnd, item.ProrateByDays, ExemptionPercent(item.Id), billed);
            if (line is not null)
            {
                yield return line;
            }
        }
    }

    // bills the days lived but not yet billed; a negative difference (move-out in a month billed in advance) is a refund
    private static InvoiceLine? MonthlyLine(
        LineKind kind,
        ChargeItem? item,
        DateOnly month,
        int livedDays,
        decimal quantity,
        decimal monthlyPriceVnd,
        bool prorate,
        decimal exemptionPercent,
        List<InvoiceLine> billed)
    {
        var itemId = item?.Id;
        var previous = billed.Where(line => line.Kind == kind && line.ChargeItemId == itemId && line.Month == month).ToList();
        var payable = (100m - exemptionPercent) / 100m;
        if (!prorate)
        {
            if (livedDays == 0 || previous.Count > 0 || quantity == 0 || payable == 0)
            {
                return null;
            }

            return new InvoiceLine(
                kind, item?.Name, itemId, null, month, null, quantity, null, monthlyPriceVnd, WholeDong(quantity * monthlyPriceVnd * payable), []);
        }

        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        var unbilledDays = livedDays - previous.Sum(line => line.Days ?? 0);
        if (unbilledDays > 0 && quantity > 0 && payable > 0)
        {
            var amount = WholeDong(quantity * monthlyPriceVnd * unbilledDays / daysInMonth * payable);
            return new InvoiceLine(kind, item?.Name, itemId, null, month, unbilledDays, quantity, null, monthlyPriceVnd, amount, []);
        }

        if (unbilledDays < 0)
        {
            var basis = previous.Last(line => line.Days > 0);
            var refund = -WholeDong(basis.AmountVnd * -unbilledDays / basis.Days!.Value);
            return new InvoiceLine(kind, item?.Name, itemId, null, month, unbilledDays, basis.Quantity, null, basis.UnitPriceVnd, refund, []);
        }

        return null;
    }

    private List<InvoiceLine> MeteredLines(Lease lease, List<InvoiceLine> billed, bool meterRequired)
    {
        var missing = new List<Guid>();
        var lines = new List<InvoiceLine>();
        foreach (var item in _area.ChargeItems.Where(item => item.Method == ChargeMethod.Metered))
        {
            var segments = new List<MeterSegment>();
            foreach (var meter in MeterHistory(item.Id))
            {
                var from = Baseline(meter, lease, billed);
                if (from is null)
                {
                    continue;
                }

                var readings = meter.Readings.ToList();
                var toIndex = readings.FindLastIndex(reading => lease.EndedOn is null || reading.ReadOn <= lease.EndedOn);
                if (toIndex <= readings.LastIndexOf(from))
                {
                    if (meterRequired && meter == CurrentMeter(item.Id) && meter.IsInUse)
                    {
                        missing.Add(meter.Id);
                    }

                    continue;
                }

                segments.Add(new MeterSegment(meter.Id, from, readings[toIndex], ShareOf(meter)));
            }

            if (segments.Count == 0)
            {
                continue;
            }

            var usage = segments.Sum(segment => segment.Usage);
            var amount = WholeDong(item.Cost(usage) * (100m - ExemptionPercent(item.Id)) / 100m);
            lines.Add(new InvoiceLine(LineKind.Charge, item.Name, item.Id, null, null, null, usage, item.Unit, item.UnitPriceVnd, amount, segments));
        }

        if (missing.Count > 0)
        {
            throw new InvoiceException(
                HousingErrorCode.MissingReading, $"{Name}: {missing.Count} meter(s) need a new reading before the invoice can be made.", missing);
        }

        return lines;
    }

    // where this lease's usage on the meter starts: the last issued reading, or the reading at move-in (empty-room usage is the owner's)
    private static MeterReading? Baseline(Meter meter, Lease lease, List<InvoiceLine> billed)
    {
        var lastBilled = billed.SelectMany(line => line.MeterSegments).LastOrDefault(segment => segment.MeterId == meter.Id);
        if (lastBilled is not null)
        {
            return lastBilled.To;
        }

        if (meter.RetiredOn < lease.StartOn)
        {
            return null;
        }

        return meter.Readings.LastOrDefault(reading => reading.ReadOn <= lease.StartOn) ?? meter.Readings[0];
    }

    private decimal ShareOf(Meter meter)
    {
        var rooms = _area.Rooms.Where(room => room.MeterHistory(meter.ChargeItemId).Contains(meter)).ToList();
        var residents = rooms.Sum(room => room._residents.Count);
        if (meter.SplitMode == SplitMode.ByResidents && residents > 0)
        {
            return (decimal)_residents.Count / residents;
        }

        return 1m / rooms.Count;
    }

    private static int DaysLived(Lease lease, DateOnly month)
    {
        var monthEnd = month.AddMonths(1).AddDays(-1);
        var from = lease.StartOn > month ? lease.StartOn : month;
        var to = lease.EndedOn is { } ended && ended < monthEnd ? ended : monthEnd;
        return to < from ? 0 : to.DayNumber - from.DayNumber + 1;
    }

    private static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);

    // amounts are exact; only a division (part months, shared meters, exemptions) can leave a fraction of a đồng
    private static decimal WholeDong(decimal amount) => Math.Round(amount, MidpointRounding.AwayFromZero);
}
