namespace Housing.Domain.Areas;

/// <summary>A room for rent with its leases, its current residents, its meters, its tab and its invoices (ADR-12, ADR-20).</summary>
public sealed class Room
{
    private readonly List<Lease> _leases = [];
    private readonly List<Tenant> _residents = [];
    private readonly List<Guid> _meterIds = [];
    private readonly Dictionary<Guid, decimal> _exemptions = [];
    private readonly List<ChargeItem> _charges = [];
    private readonly List<Invoice> _invoices = [];
    private Area _area;

    internal Room(Area area, Guid id, string name)
        : this(id, name)
    {
        _area = area;
    }

    // for EF Core, which sets the area
    private Room(Guid id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name.Trim();
        _area = null!;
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
        MeterHistory().GroupBy(meter => meter.FeeId).Select(group => group.Last()).Where(meter => meter.IsInUse).ToList();

    /// <summary>Exemptions by fee, in percent: 100 means the room does not pay that item.</summary>
    public IReadOnlyDictionary<Guid, decimal> Exemptions => _exemptions.AsReadOnly();

    /// <summary>The room's tab: the owner's items not issued yet (a penalty, a repair, a credit), on the tab or on a draft, oldest first (ADR-18, ADR-21).</summary>
    public IReadOnlyList<ChargeItem> Tab =>
        _charges.Where(item => item.Status is ChargeItemStatus.OnTab or ChargeItemStatus.Draft).ToList();

    /// <summary>What the room still owes on its issued invoices.</summary>
    public decimal Owed => _invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).Sum(invoice => invoice.Balance);

    /// <summary>Every invoice of this room: drafts, issued and voided, oldest first.</summary>
    public IReadOnlyList<Invoice> Invoices => _invoices.AsReadOnly();

    /// <summary>The lease in force, or null if the room is not let.</summary>
    public Lease? CurrentLease => _leases.Find(lease => lease.IsActive);

    internal void AddLease(Lease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (CurrentLease is not null)
        {
            throw new RoomException(RoomException.RoomAlreadyLet);
        }

        if (_leases.Count > 0 && lease.MovedInOn < _leases[^1].EndedOn)
        {
            throw new RoomException(RoomException.LeaseStartsBeforeLastEnded, $"{Name}: a new lease cannot start before the last one ended on {_leases[^1].EndedOn}.");
        }

        lease.LetRoom(Id);
        _leases.Add(lease);
    }

    internal void AddResident(Tenant tenant) => _residents.Add(tenant);

    internal void RemoveResident(Tenant tenant) => _residents.Remove(tenant);

    /// <summary>Point this room to a meter for its item; it replaces the room's earlier meter for that item. A shared meter is attached to each of its rooms.</summary>
    /// <param name="meter">A meter in use in this room's area.</param>
    public void AttachMeter(Meter meter)
    {
        ArgumentNullException.ThrowIfNull(meter);
        if (!_area.Meters.Contains(meter))
        {
            throw new InvoiceException(InvoiceException.MeterNotFound, meterIds: [meter.Id]);
        }

        if (!meter.IsInUse)
        {
            throw new InvoiceException(InvoiceException.MeterRetired, meterIds: [meter.Id]);
        }

        if (CurrentMeter(meter.FeeId) == meter)
        {
            return;
        }

        _meterIds.Add(meter.Id);
    }

    internal Meter? CurrentMeter(Guid feeId) => MeterHistory().LastOrDefault(meter => meter.FeeId == feeId);

    // every meter this room has used for the item, oldest first, retired ones included
    internal IEnumerable<Meter> MeterHistory(Guid feeId) => MeterHistory().Where(meter => meter.FeeId == feeId).Distinct();

    // every meter this room has used, in the order they were attached; the area's meters are looked up by id
    private IEnumerable<Meter> MeterHistory() => _meterIds.Select(id => _area.Meters.First(meter => meter.Id == id));

    /// <summary>Exempt this room from a fee, fully (100) or partly; 0 removes the exemption.</summary>
    /// <param name="feeId">The fee.</param>
    /// <param name="percent">0 to 100.</param>
    public void Exempt(Guid feeId, decimal percent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(percent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, 100m);
        _area.GetFee(feeId);
        if (percent == 0m)
        {
            _exemptions.Remove(feeId);
            return;
        }

        _exemptions[feeId] = percent;
    }

    /// <summary>Put an amount on the room's tab (a late penalty, a repair, damages); it goes on the next month's invoice, or on the final invoice at move-out.</summary>
    /// <param name="name">A short label, such as "Late payment".</param>
    /// <param name="amount">The amount; negative for a discount.</param>
    /// <param name="addedOn">The day the owner added it; it is billed in the following month.</param>
    /// <param name="note">A note printed on the invoice, such as "3 days late".</param>
    /// <returns>The item on the tab.</returns>
    public ChargeItem AddCharge(string name, decimal amount, DateOnly addedOn, string? note = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (amount == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "An amount of 0 adds nothing.");
        }

        var item = new ChargeItem(
            Guid.CreateVersion7(), name.Trim(), amount, FirstOfMonth(addedOn).AddMonths(1), string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        _charges.Add(item);
        return item;
    }

    /// <summary>Cancel one of the owner's items that is not issued yet; if it is on a draft, it leaves the draft (ADR-21).</summary>
    /// <param name="itemId">The item on the tab.</param>
    /// <param name="reason">Why it is cancelled; required.</param>
    public void CancelCharge(Guid itemId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var item = _charges.Find(item => item.Id == itemId && item.Status is ChargeItemStatus.OnTab or ChargeItemStatus.Draft)
            ?? throw new InvoiceException(InvoiceException.ChargeNotOnTab);
        if (item.InvoiceId is { } draftId)
        {
            _invoices.Find(invoice => invoice.Id == draftId)?.RemoveItem(item);
        }

        item.Cancel(reason.Trim());
    }

    internal decimal ExemptionPercent(Guid feeId) => _exemptions.GetValueOrDefault(feeId);

    /// <summary>
    /// Make a draft invoice for a lease and a month (ADR-11, ADR-13, ADR-18): rent and monthly fees for every month up to this one
    /// that is not fully billed yet (a refund item after a move-out in a month already billed), metered usage since the last issued
    /// invoice, and the tab's items for this month or earlier (all of them on the final invoice of an ended lease).
    /// A new draft for the same lease and month replaces the old draft; the owner's items on it go back to the tab first.
    /// </summary>
    /// <param name="lease">A lease of this room.</param>
    /// <param name="year">The year of the invoice month.</param>
    /// <param name="month">The invoice month, 1 to 12.</param>
    /// <returns>The draft invoice.</returns>
    /// <exception cref="InvoiceException">A meter of this room has no reading since the last invoice (<see cref="InvoiceException.MissingReading"/>).</exception>
    public Invoice CreateInvoice(Lease lease, int year, int month)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (!_leases.Contains(lease))
        {
            throw new InvoiceException(InvoiceException.LeaseNotForRoom);
        }

        var target = new DateOnly(year, month, 1);
        var startMonth = FirstOfMonth(lease.MovedInOn);
        if (target < startMonth)
        {
            throw new InvoiceException(InvoiceException.MonthOutsideLease, $"The lease of {lease.Renter.Name} starts after {month}/{year}.");
        }

        if (lease.EndedOn is { } endedOn && target > FirstOfMonth(endedOn))
        {
            throw new InvoiceException(InvoiceException.MonthOutsideLease, $"The lease of {lease.Renter.Name} ended before {month}/{year}.");
        }

        var oldDraft = _invoices.Find(invoice =>
            invoice.Status == InvoiceStatus.Draft && invoice.LeaseId == lease.Id && invoice.Year == year && invoice.Month == month);
        if (oldDraft is not null)
        {
            oldDraft.Discard();
            _invoices.Remove(oldDraft);
        }

        var billed = _invoices
            .Where(invoice => invoice.Status == InvoiceStatus.Issued && invoice.LeaseId == lease.Id)
            .SelectMany(invoice => invoice.Items)
            .ToList();

        var items = new List<ChargeItem>();
        for (var current = startMonth; current <= target; current = current.AddMonths(1))
        {
            items.AddRange(MonthlyItems(lease, current, target, billed));
        }

        // the first invoice is made at move-in, before any usage can be read
        var meterRequired = !(target == startMonth && billed.Count == 0);
        items.AddRange(MeteredItems(lease, target, billed, meterRequired));
        items.AddRange(_charges.Where(item => item.Status == ChargeItemStatus.OnTab && (!lease.IsActive || item.Period <= target)));

        var draft = new Invoice(this, Guid.CreateVersion7(), lease.Id, year, month, _area.DueDays, items);
        _invoices.Add(draft);
        return draft;
    }

    private IEnumerable<ChargeItem> MonthlyItems(Lease lease, DateOnly month, DateOnly period, List<ChargeItem> billed)
    {
        var livedDays = DaysLived(lease, month);
        var rent = MonthlyItem(null, month, period, livedDays, 1, lease.MonthlyRent, prorate: true, 0m, billed);
        if (rent is not null)
        {
            yield return rent;
        }

        foreach (var item in _area.Fees.Where(item => item.Method != FeeMethod.Metered))
        {
            var quantity = item.Method == FeeMethod.PerPerson ? _residents.Count : 1;
            var fee = MonthlyItem(
                item, month, period, livedDays, quantity, item.UnitPrice, prorate: false, ExemptionPercent(item.Id), billed);
            if (fee is not null)
            {
                yield return fee;
            }
        }
    }

    // bills the days lived but not yet billed; a negative difference (move-out in a month billed in advance) is a refund
    private static ChargeItem? MonthlyItem(
        Fee? fee,
        DateOnly month,
        DateOnly period,
        int livedDays,
        decimal quantity,
        decimal monthlyPrice,
        bool prorate,
        decimal exemptionPercent,
        List<ChargeItem> billed)
    {
        var feeId = fee?.Id;
        var previous = billed.Where(item => item.FeeId == feeId && item.CoversMonth == month).ToList();
        var payable = (100m - exemptionPercent) / 100m;
        if (!prorate)
        {
            if (livedDays == 0 || previous.Count > 0 || quantity == 0 || payable == 0)
            {
                return null;
            }

            return new ChargeItem(
                Guid.CreateVersion7(), fee?.Name, quantity * monthlyPrice * payable, period,
                feeId: feeId, coversMonth: month, quantity: quantity, unitPrice: monthlyPrice);
        }

        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        var unbilledDays = livedDays - previous.Sum(item => item.Days ?? 0);
        if (unbilledDays > 0 && quantity > 0 && payable > 0)
        {
            var amount = quantity * monthlyPrice * unbilledDays / daysInMonth * payable;
            return new ChargeItem(
                Guid.CreateVersion7(), fee?.Name, amount, period,
                feeId: feeId, coversMonth: month, days: unbilledDays, quantity: quantity, unitPrice: monthlyPrice);
        }

        if (unbilledDays < 0)
        {
            var basis = previous.Last(item => item.Days > 0);
            var refund = -(basis.Amount * -unbilledDays / basis.Days!.Value);
            return new ChargeItem(
                Guid.CreateVersion7(), fee?.Name, refund, period,
                feeId: feeId, coversMonth: month, days: unbilledDays, quantity: basis.Quantity, unitPrice: basis.UnitPrice);
        }

        return null;
    }

    private List<ChargeItem> MeteredItems(Lease lease, DateOnly period, List<ChargeItem> billed, bool meterRequired)
    {
        var missing = new List<Guid>();
        var items = new List<ChargeItem>();
        foreach (var item in _area.Fees.Where(item => item.Method == FeeMethod.Metered))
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
            var amount = item.Cost(usage) * (100m - ExemptionPercent(item.Id)) / 100m;
            items.Add(new ChargeItem(
                Guid.CreateVersion7(), item.Name, amount, period,
                feeId: item.Id, quantity: usage, unit: item.Unit, unitPrice: item.UnitPrice, meterSegments: segments));
        }

        if (missing.Count > 0)
        {
            throw new InvoiceException(
                InvoiceException.MissingReading, $"{Name}: {missing.Count} meter(s) need a new reading before the invoice can be made.", missing);
        }

        return items;
    }

    // where this lease's usage on the meter starts: the last issued reading, or the reading at move-in (empty-room usage is the owner's)
    private static MeterReading? Baseline(Meter meter, Lease lease, List<ChargeItem> billed)
    {
        var lastBilled = billed.SelectMany(item => item.MeterSegments ?? []).LastOrDefault(segment => segment.MeterId == meter.Id);
        if (lastBilled is not null)
        {
            return lastBilled.To;
        }

        if (meter.RetiredOn < lease.MovedInOn)
        {
            return null;
        }

        return meter.Readings.LastOrDefault(reading => reading.ReadOn <= lease.MovedInOn) ?? meter.Readings[0];
    }

    private decimal ShareOf(Meter meter)
    {
        var rooms = _area.Rooms.Where(room => room.MeterHistory(meter.FeeId).Contains(meter)).ToList();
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
        var from = lease.MovedInOn > month ? lease.MovedInOn : month;
        var to = lease.EndedOn is { } ended && ended < monthEnd ? ended : monthEnd;
        return to < from ? 0 : to.DayNumber - from.DayNumber + 1;
    }

    private static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);
}
