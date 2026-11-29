namespace Housing.Domain.Areas;

/// <summary>A room for rent. It owns its leases and its list of current residents; both change only through its methods (ADR-12).</summary>
public sealed class Room
{
    private readonly Area _area;
    private readonly List<Lease> _leases = [];
    private readonly List<Tenant> _residents = [];
    private readonly List<Meter> _meterHistory = [];
    private readonly Dictionary<Guid, decimal> _exemptions = [];
    private readonly List<ChargeItem> _tab = [];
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
        _meterHistory.GroupBy(meter => meter.FeeId).Select(group => group.Last()).Where(meter => meter.IsInUse).ToList();

    /// <summary>Exemptions by fee, in percent: 100 means the room does not pay that item.</summary>
    public IReadOnlyDictionary<Guid, decimal> Exemptions => _exemptions.AsReadOnly();

    /// <summary>The room's tab: the owner's items waiting for an invoice (a penalty, a repair, a credit), oldest first (ADR-18).</summary>
    public IReadOnlyList<ChargeItem> Tab => _tab.AsReadOnly();

    /// <summary>What the room still owes on its issued invoices.</summary>
    public decimal OwedVnd => _invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).Sum(invoice => invoice.BalanceVnd);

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
            throw new RoomException(RoomException.RoomAlreadyLet);
        }

        if (_leases.Count > 0 && startOn < _leases[^1].EndedOn)
        {
            throw new RoomException(RoomException.LeaseStartsBeforeLastEnded, $"{Name}: a new lease cannot start before the last one ended on {_leases[^1].EndedOn}.");
        }

        var lease = new Lease(Guid.CreateVersion7(), holder, startOn, contractEndOn, monthlyRentVnd, depositVnd, contractDocumentId, firstInvoice);
        _leases.Add(lease);
        return lease;
    }

    /// <summary>End the lease in force, for a move-out or before a renewal.</summary>
    /// <param name="endedOn">The last day of the lease.</param>
    public void EndLease(DateOnly endedOn)
    {
        var lease = CurrentLease ?? throw new RoomException(RoomException.NoLeaseInForce);
        lease.End(endedOn);
    }

    /// <summary>A person starts living here; they must not live in another room of this area (ADR-12).</summary>
    /// <param name="tenant">The new resident.</param>
    public void MoveIn(Tenant tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        if (_area.Rooms.FirstOrDefault(room => room._residents.Exists(resident => resident.Id == tenant.Id)) is { } current)
        {
            throw new RoomException(RoomException.ResidentLivesElsewhere, $"{tenant.Name} already lives in {current.Name}.");
        }

        _residents.Add(tenant);
    }

    /// <summary>A person stops living here.</summary>
    /// <param name="tenantId">The resident's id.</param>
    public void MoveOut(Guid tenantId)
    {
        if (_residents.RemoveAll(resident => resident.Id == tenantId) == 0)
        {
            throw new RoomException(RoomException.ResidentNotFound);
        }
    }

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

        _meterHistory.Add(meter);
    }

    internal Meter? CurrentMeter(Guid feeId) => _meterHistory.LastOrDefault(meter => meter.FeeId == feeId);

    // every meter this room has used for the item, oldest first, retired ones included
    internal IEnumerable<Meter> MeterHistory(Guid feeId) =>
        _meterHistory.Where(meter => meter.FeeId == feeId).Distinct();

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
    /// <param name="amountVnd">The amount; negative for a discount.</param>
    /// <param name="addedOn">The day the owner added it; it is billed in the following month.</param>
    /// <param name="note">A note printed on the invoice, such as "3 days late".</param>
    /// <returns>The item on the tab.</returns>
    public ChargeItem AddCharge(string name, decimal amountVnd, DateOnly addedOn, string? note = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (amountVnd == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountVnd), amountVnd, "An amount of 0 adds nothing.");
        }

        var item = new ChargeItem(
            Guid.CreateVersion7(), ChargeKind.Manual, name.Trim(), amountVnd, FirstOfMonth(addedOn).AddMonths(1), string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        _tab.Add(item);
        return item;
    }

    internal decimal ExemptionPercent(Guid feeId) => _exemptions.GetValueOrDefault(feeId);

    internal void TakeOffTab(IEnumerable<ChargeItem> items)
    {
        var ids = items.Select(item => item.Id).ToHashSet();
        _tab.RemoveAll(item => ids.Contains(item.Id));
    }

    internal void PutBackOnTab(IEnumerable<ChargeItem> items) => _tab.AddRange(items);

    /// <summary>
    /// Make a draft invoice for a lease and a month (ADR-11, ADR-13, ADR-18): rent and monthly fees for every month up to this one
    /// that is not fully billed yet (a refund item after a move-out in a month already billed), metered usage since the last issued
    /// invoice, and the tab's items for this month or earlier (all of them on the final invoice of an ended lease).
    /// A new draft for the same lease and month replaces the old draft.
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
        var startMonth = FirstOfMonth(lease.StartOn);
        if (target < startMonth)
        {
            throw new InvoiceException(InvoiceException.MonthOutsideLease, $"The lease of {lease.Holder.Name} starts after {month}/{year}.");
        }

        if (lease.EndedOn is { } endedOn && target > FirstOfMonth(endedOn))
        {
            throw new InvoiceException(InvoiceException.MonthOutsideLease, $"The lease of {lease.Holder.Name} ended before {month}/{year}.");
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
        items.AddRange(_tab.Where(item => !lease.IsActive || item.Period <= target));

        _invoices.RemoveAll(invoice =>
            invoice.Status == InvoiceStatus.Draft && invoice.LeaseId == lease.Id && invoice.Year == year && invoice.Month == month);
        var draft = new Invoice(this, Guid.CreateVersion7(), lease.Id, year, month, _area.DueDays, items);
        _invoices.Add(draft);
        return draft;
    }

    private IEnumerable<ChargeItem> MonthlyItems(Lease lease, DateOnly month, DateOnly period, List<ChargeItem> billed)
    {
        var livedDays = DaysLived(lease, month);
        var rent = MonthlyItem(ChargeKind.Rent, null, month, period, livedDays, 1, lease.MonthlyRentVnd, prorate: true, 0m, billed);
        if (rent is not null)
        {
            yield return rent;
        }

        foreach (var item in _area.Fees.Where(item => item.Method != FeeMethod.Metered))
        {
            var quantity = item.Method == FeeMethod.PerPerson ? _residents.Count : 1;
            var fee = MonthlyItem(
                ChargeKind.Fee, item, month, period, livedDays, quantity, item.UnitPriceVnd, prorate: false, ExemptionPercent(item.Id), billed);
            if (fee is not null)
            {
                yield return fee;
            }
        }
    }

    // bills the days lived but not yet billed; a negative difference (move-out in a month billed in advance) is a refund
    private static ChargeItem? MonthlyItem(
        ChargeKind kind,
        Fee? fee,
        DateOnly month,
        DateOnly period,
        int livedDays,
        decimal quantity,
        decimal monthlyPriceVnd,
        bool prorate,
        decimal exemptionPercent,
        List<ChargeItem> billed)
    {
        var feeId = fee?.Id;
        var previous = billed.Where(item => item.Kind == kind && item.FeeId == feeId && item.CoversMonth == month).ToList();
        var payable = (100m - exemptionPercent) / 100m;
        if (!prorate)
        {
            if (livedDays == 0 || previous.Count > 0 || quantity == 0 || payable == 0)
            {
                return null;
            }

            return new ChargeItem(
                Guid.CreateVersion7(), kind, fee?.Name, WholeDong(quantity * monthlyPriceVnd * payable), period,
                FeeId: feeId, CoversMonth: month, Quantity: quantity, UnitPriceVnd: monthlyPriceVnd);
        }

        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        var unbilledDays = livedDays - previous.Sum(item => item.Days ?? 0);
        if (unbilledDays > 0 && quantity > 0 && payable > 0)
        {
            var amount = WholeDong(quantity * monthlyPriceVnd * unbilledDays / daysInMonth * payable);
            return new ChargeItem(
                Guid.CreateVersion7(), kind, fee?.Name, amount, period,
                FeeId: feeId, CoversMonth: month, Days: unbilledDays, Quantity: quantity, UnitPriceVnd: monthlyPriceVnd);
        }

        if (unbilledDays < 0)
        {
            var basis = previous.Last(item => item.Days > 0);
            var refund = -WholeDong(basis.AmountVnd * -unbilledDays / basis.Days!.Value);
            return new ChargeItem(
                Guid.CreateVersion7(), kind, fee?.Name, refund, period,
                FeeId: feeId, CoversMonth: month, Days: unbilledDays, Quantity: basis.Quantity, UnitPriceVnd: basis.UnitPriceVnd);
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
            var amount = WholeDong(item.Cost(usage) * (100m - ExemptionPercent(item.Id)) / 100m);
            items.Add(new ChargeItem(
                Guid.CreateVersion7(), ChargeKind.Fee, item.Name, amount, period,
                FeeId: item.Id, Quantity: usage, Unit: item.Unit, UnitPriceVnd: item.UnitPriceVnd, MeterSegments: segments));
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

        if (meter.RetiredOn < lease.StartOn)
        {
            return null;
        }

        return meter.Readings.LastOrDefault(reading => reading.ReadOn <= lease.StartOn) ?? meter.Readings[0];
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
        var from = lease.StartOn > month ? lease.StartOn : month;
        var to = lease.EndedOn is { } ended && ended < monthEnd ? ended : monthEnd;
        return to < from ? 0 : to.DayNumber - from.DayNumber + 1;
    }

    private static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);

    // amounts are exact; only a division (part months, shared meters, exemptions) can leave a fraction of a đồng
    private static decimal WholeDong(decimal amount) => Math.Round(amount, MidpointRounding.AwayFromZero);
}
