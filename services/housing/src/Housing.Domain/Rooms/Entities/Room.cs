namespace Housing.Domain.Rooms.Entities;

/// <summary>
/// A room for rent with its own prices, its current residents, its meters, its tab and its invoices (ADR-12, ADR-26, ADR-27, ADR-31). Its
/// leases are papers that point to it (<see cref="Lease.RoomId"/>); the room does not hold them (ADR-32).
/// </summary>
public sealed class Room
{
    private readonly List<Tenant> _residents = [];
    private readonly List<Meter> _meters = [];
    private readonly Dictionary<Guid, decimal> _prices = [];
    private readonly List<Charge> _charges = [];
    private readonly List<Invoice> _invoices = [];
    private Area _area;

    internal Room(Area area, Guid id, string code, string name, RoomKind kind)
        : this(id, code, name)
    {
        _area = area;
        Kind = kind;
    }

    // for EF Core, which sets the area
    private Room(Guid id, string code, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Code = code;
        Name = name.Trim();
        _area = null!;
    }

    /// <summary>The room's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>
    /// The short code the owner and the app use, such as "P1"; unique among the rooms in use of its area, and written with the area's
    /// code, "AT1_P1" (ADR-41).
    /// </summary>
    public string Code { get; private set; }

    /// <summary>The room's full name, such as "Room 1, ground floor"; two rooms may share one.</summary>
    public string Name { get; private set; }

    /// <summary>What is let: a room, a kiosk, a house or an annex; it decides which of the area's charges the room pays (ADR-60).</summary>
    public RoomKind Kind { get; private set; }

    /// <summary>The area the room is in, with its charge types.</summary>
    public Area Area => _area;

    /// <summary>The people living here now.</summary>
    public IReadOnlyList<Tenant> Residents => _residents.AsReadOnly();

    /// <summary>Every meter of this room, in use or retired, oldest first; at most one in use per metered charge type (ADR-31).</summary>
    public IReadOnlyList<Meter> Meters => _meters.AsReadOnly();

    /// <summary>
    /// The room's own prices by charge type: its rent and deposit, set by its lease (ADR-40, ADR-41), and any own price for another per-room
    /// or manual type; other types use the area's price (ADR-27). A price for a type the area removed is not shown (ADR-39).
    /// </summary>
    public IReadOnlyDictionary<Guid, decimal> Prices =>
        _prices.Where(price => _area.ChargeTypes.Any(type => type.Id == price.Key)).ToDictionary().AsReadOnly();

    /// <summary>The room's tab: the owner's items not issued yet (a penalty, a repair, a credit), on the tab or on a draft, oldest first (ADR-18, ADR-21).</summary>
    public IReadOnlyList<Charge> Tab =>
        _charges.Where(item => item.Status is ChargeStatus.OnTab or ChargeStatus.Draft).ToList();

    /// <summary>The owner's items cancelled before any invoice took them; those of a voided invoice stay on it (ADR-21).</summary>
    public IReadOnlyList<Charge> Cancelled =>
        _charges.Where(item => item.Status == ChargeStatus.Cancelled && item.InvoiceId is null).ToList();

    /// <summary>What the room still owes on its issued invoices.</summary>
    public decimal Owed => _invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).Sum(invoice => invoice.Balance);

    /// <summary>Every invoice of this room: drafts, issued and voided, oldest first.</summary>
    public IReadOnlyList<Invoice> Invoices => _invoices.AsReadOnly();

    /// <summary>The day the room was taken out of use (pulled down, merged), or null while it is in use (ADR-37).</summary>
    public DateOnly? RemovedOn { get; private set; }

    /// <summary>
    /// Take the room out of use, such as when it is pulled down. Nobody may live in it and no draft may wait. Its meters and their
    /// readings are deleted; its invoices, charges and leases are kept and still show it. A removed room takes no new lease, resident,
    /// meter, price, charge or invoice (ADR-37, ADR-54).
    /// </summary>
    /// <param name="removedOn">The day it was taken out of use.</param>
    /// <exception cref="InvoiceException">The room has a draft (<see cref="InvoiceException.DraftWaiting"/>).</exception>
    public void Remove(DateOnly removedOn)
    {
        EnsureInUse();
        if (_residents.Count > 0)
        {
            throw new RoomException(RoomException.RoomHasResidents, $"{Code} still has {_residents.Count} resident(s).");
        }

        EnsureNoDraftWaits();
        if (_meters.Exists(meter => meter.IsInUse && meter.BehindRoomId is not null))
        {
            throw new InvoiceException(InvoiceException.MeterStillBehind);
        }

        _meters.Clear();
        RemovedOn = removedOn;
    }

    /// <summary>
    /// Change the room's code, such as from "P1" to "P01"; it must be new among the rooms in use of its area, which the Application
    /// ring checks (<see cref="RoomException.DuplicateRoomCode"/>). Invoices, meters and leases link by id, so they now show the new
    /// code (ADR-41).
    /// </summary>
    /// <param name="code">The new code.</param>
    public void ChangeCode(string code)
    {
        EnsureInUse();
        Code = Codes.Check(code);
    }

    /// <summary>Change the room's full name.</summary>
    /// <param name="name">The new name.</param>
    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        EnsureInUse();
        Name = name.Trim();
    }

    /// <summary>Change what the room is, such as from a room to a kiosk; invoices made from now on have the charges of the new kind (ADR-60).</summary>
    /// <param name="kind">The new kind.</param>
    public void ChangeKind(RoomKind kind)
    {
        EnsureInUse();
        Kind = kind;
    }

    internal void EnsureInUse()
    {
        if (RemovedOn is not null)
        {
            throw new RoomException(RoomException.RoomRemoved, $"{Code} was removed on {RemovedOn}.");
        }
    }

    internal void AddResident(Tenant tenant)
    {
        EnsureInUse();
        _residents.Add(tenant);
    }

    // a room is left with nothing owed either way; a draft's worked-out charges are not owed yet, the owner's charges are (ADR-53)
    internal void RemoveResident(Tenant tenant)
    {
        if (_residents.Count == 1 && (Tab.Count > 0 || _invoices.Exists(invoice => invoice.Status == InvoiceStatus.Issued && !invoice.IsPaid)))
        {
            throw new RoomException(RoomException.RoomNotSettled, $"{Code} still has an unpaid invoice or a charge on its tab.");
        }

        _residents.Remove(tenant);
    }

    /// <summary>Refuse a new reading, a void or the room's removal while a draft waits: the month is closed at the reading on the draft, and what comes after is the next month's (ADR-54).</summary>
    /// <exception cref="InvoiceException">The room has a draft (<see cref="InvoiceException.DraftWaiting"/>).</exception>
    public void EnsureNoDraftWaits()
    {
        if (_invoices.Find(invoice => invoice.Status == InvoiceStatus.Draft) is { } waiting)
        {
            throw new InvoiceException(InvoiceException.DraftWaiting, $"{Code} still has a draft for {waiting.Month}/{waiting.Year}.");
        }
    }

    /// <summary>Refuse while a voided month was not made again: nothing would ask for it once the room is empty (ADR-55).</summary>
    /// <exception cref="InvoiceException">A voided month is not billed again (<see cref="InvoiceException.EarlierMonthVoided"/>).</exception>
    public void EnsureNoMonthToMakeAgain()
    {
        if (MonthsToMakeAgain() is [Invoice voided, ..])
        {
            throw new InvoiceException(
                InvoiceException.EarlierMonthVoided, $"{Code}: the invoice for {voided.Month}/{voided.Year} was voided; make it again first, or give the room back.");
        }
    }

    // a meter measures the type, or a charge of it waits on the tab or a draft
    internal bool Uses(Guid chargeTypeId) =>
        _meters.Exists(meter => meter.ChargeTypeId == chargeTypeId)
        || _charges.Exists(item => item.ChargeTypeId == chargeTypeId && item.Status is ChargeStatus.OnTab or ChargeStatus.Draft);

    /// <summary>Install a meter in this room for a metered charge type of its area, such as electricity or water (ADR-31).</summary>
    /// <param name="chargeTypeId">The metered charge type it measures.</param>
    /// <param name="installedOn">The day it was installed; its first reading.</param>
    /// <param name="startValue">The number on the meter when installed.</param>
    /// <returns>The new meter.</returns>
    /// <exception cref="InvoiceException">The room already has a meter in use for that type (<see cref="InvoiceException.MeterAlreadyInUse"/>).</exception>
    public Meter AddMeter(Guid chargeTypeId, DateOnly installedOn, int startValue)
    {
        EnsureInUse();
        if (_area.GetChargeType(chargeTypeId).Method != ChargeMethod.Metered)
        {
            throw new InvoiceException(InvoiceException.ChargeTypeNotMetered);
        }

        if (_meters.Exists(meter => meter.ChargeTypeId == chargeTypeId && meter.IsInUse))
        {
            throw new InvoiceException(InvoiceException.MeterAlreadyInUse);
        }

        Meter meter = new Meter(Guid.CreateVersion7(), chargeTypeId, installedOn, startValue);
        _meters.Add(meter);
        return meter;
    }

    /// <summary>Replace one of this room's meters: retire it with its final reading and install a new one for the same charge type.</summary>
    /// <param name="oldMeterId">The meter taken out.</param>
    /// <param name="replacedOn">The day of the swap.</param>
    /// <param name="oldFinalValue">The last number on the old meter.</param>
    /// <param name="newStartValue">The first number on the new meter.</param>
    /// <returns>The new meter.</returns>
    public Meter ReplaceMeter(Guid oldMeterId, DateOnly replacedOn, int oldFinalValue, int newStartValue)
    {
        Meter oldMeter = GetMeter(oldMeterId);
        oldMeter.Retire(replacedOn, oldFinalValue);
        Meter meter = AddMeter(oldMeter.ChargeTypeId, replacedOn, newStartValue);
        meter.PutBehind(oldMeter.BehindRoomId);
        return meter;
    }

    /// <summary>
    /// Say that one of this room's meters is behind another room's, such as an annex fed from the house: the house's meter counts the
    /// annex's usage too, so the house's bill takes it off (ADR-61). A meter that replaces it stays behind.
    /// </summary>
    /// <param name="meterId">The meter in use that is behind.</param>
    /// <param name="main">The other room, in the same area, with a meter in use for the same charge type; null when it is behind none any more.</param>
    /// <exception cref="InvoiceException">The two meters do not fit (<see cref="InvoiceException.MeterCannotBeBehind"/>).</exception>
    public void PutMeterBehind(Guid meterId, Room? main)
    {
        EnsureInUse();
        Meter meter = GetMeter(meterId);
        if (main is not null)
        {
            Meter? mainMeter = main._meters.Find(item => item.ChargeTypeId == meter.ChargeTypeId && item.IsInUse);
            if (main == this || mainMeter is null || mainMeter.BehindRoomId is not null || MetersBehind(meter.ChargeTypeId).Any(item => item.IsInUse))
            {
                throw new InvoiceException(InvoiceException.MeterCannotBeBehind, $"The meter of {Code} cannot be behind one of {main.Code}.", [meterId]);
            }
        }

        meter.PutBehind(main?.Id);
    }

    /// <summary>Remove a meter added by mistake, with its readings, while none of its usage is on an invoice; otherwise replace it (ADR-39).</summary>
    /// <param name="meterId">The meter.</param>
    /// <exception cref="InvoiceException">Its usage is on a draft or an issued invoice (<see cref="InvoiceException.MeterBilled"/>).</exception>
    public void RemoveMeter(Guid meterId)
    {
        Meter meter = GetMeter(meterId);
        if (BilledSegments(meterId).Any())
        {
            throw new InvoiceException(InvoiceException.MeterBilled, meterIds: [meterId]);
        }

        _meters.Remove(meter);
    }

    /// <summary>
    /// Remove a meter's last reading, such as one typed wrong, so the right one can be recorded. Only for a meter in use, never its
    /// install reading, and not while the reading is on a draft or an issued invoice (ADR-39).
    /// </summary>
    /// <param name="meterId">The meter.</param>
    public void RemoveLastReading(Guid meterId)
    {
        Meter meter = GetMeter(meterId);
        MeterReading last = meter.Readings[^1];
        bool billed = BilledSegments(meterId).Any(segment => segment.From == last || segment.To == last);
        if (!meter.IsInUse || meter.Readings.Count == 1 || billed)
        {
            throw new InvoiceException(InvoiceException.ReadingNotRemovable, meterIds: [meterId]);
        }

        meter.RemoveLastReading();
    }

    /// <summary>
    /// Set the room's own price for a per-room charge type, such as its internet, or its own default for a manual one; invoices and
    /// charges made from now on use it. The rent and the deposit come only from a signed lease (ADR-40, ADR-41).
    /// </summary>
    /// <param name="chargeTypeId">A per-room or manual charge type of the area, other than RENT and DEPOSIT.</param>
    /// <param name="price">The price for one period, or the manual charge's default amount.</param>
    public void SetPrice(Guid chargeTypeId, decimal price)
    {
        EnsureInUse();
        ArgumentOutOfRangeException.ThrowIfNegative(price);
        if (_area.GetChargeType(chargeTypeId).Method is not (ChargeMethod.PerRoom or ChargeMethod.Manual))
        {
            throw new InvoiceException(InvoiceException.PriceNotPerRoom);
        }

        EnsureNotFromLease(chargeTypeId);
        _prices[chargeTypeId] = price;
    }

    /// <summary>Remove the room's own price for a charge type; invoices and charges made from now on use the area's price (ADR-39).</summary>
    /// <param name="chargeTypeId">The charge type, other than RENT and DEPOSIT, which come from the lease.</param>
    public void RemovePrice(Guid chargeTypeId)
    {
        EnsureInUse();
        EnsureNotFromLease(chargeTypeId);
        _prices.Remove(chargeTypeId);
    }

    // a signed lease gives the room its rent and its deposit, for the area's types coded RENT and DEPOSIT (ADR-41)
    internal void TakePricesFrom(Lease lease)
    {
        _prices[_area.FindChargeType(Area.RentCode).Id] = lease.MonthlyRent;
        _prices[_area.FindChargeType(Area.DepositCode).Id] = lease.Deposit;
    }

    private void EnsureNotFromLease(Guid chargeTypeId)
    {
        if (chargeTypeId == _area.FindChargeType(Area.RentCode).Id || chargeTypeId == _area.FindChargeType(Area.DepositCode).Id)
        {
            throw new RoomException(RoomException.PriceFromLease);
        }
    }

    /// <summary>
    /// Put one of the owner's amounts on the room's tab: a deposit, the papers at move-in, a late penalty, a repair, a credit. It goes on
    /// the next invoice made for the room (ADR-26, ADR-27).
    /// </summary>
    /// <param name="chargeTypeId">The kind of money, one of the area's charge types.</param>
    /// <param name="amount">The amount, negative for a credit; null to use the room's own amount for the type (the deposit on its lease), else the type's price.</param>
    /// <param name="addedOn">The day the owner added it.</param>
    /// <param name="note">A note printed on the invoice, such as "3 days late".</param>
    /// <returns>The charge on the tab.</returns>
    public Charge AddCharge(Guid chargeTypeId, decimal? amount, DateOnly addedOn, string? note = null)
    {
        EnsureInUse();
        ChargeType type = _area.GetChargeType(chargeTypeId);
        decimal? price = _prices.TryGetValue(type.Id, out decimal own) ? own : type.UnitPrice;
        decimal value = amount ?? price ?? throw new InvoiceException(InvoiceException.AmountNeeded);
        if (value == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "An amount of 0 adds nothing.");
        }

        Charge item = new Charge(
            Guid.CreateVersion7(), type.Id, type.Name, value, string.IsNullOrWhiteSpace(note) ? null : note.Trim(), addedOn: addedOn);
        _charges.Add(item);
        return item;
    }

    /// <summary>Cancel one of the owner's items that is not issued yet; if it is on a draft, it leaves the draft (ADR-21).</summary>
    /// <param name="itemId">The item on the tab.</param>
    /// <param name="reason">Why it is cancelled; required.</param>
    public void CancelCharge(Guid itemId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Charge item = _charges.Find(item => item.Id == itemId && item.Status is ChargeStatus.OnTab or ChargeStatus.Draft)
            ?? throw new InvoiceException(InvoiceException.ChargeNotOnTab);
        if (item.InvoiceId is { } draftId)
        {
            _invoices.Find(invoice => invoice.Id == draftId)?.RemoveItem(item);
        }

        item.Cancel(reason.Trim());
    }

    /// <summary>Remove one of the room's drafts; the owner's charges on it go back to the tab, the ones it worked out go with it (ADR-39).</summary>
    /// <param name="invoiceId">The draft.</param>
    /// <exception cref="InvoiceException">The invoice is issued or voided (<see cref="InvoiceException.InvoiceNotDraft"/>).</exception>
    public void RemoveDraft(Guid invoiceId)
    {
        Invoice invoice = _invoices.Find(invoice => invoice.Id == invoiceId) ?? throw new InvoiceException(InvoiceException.InvoiceNotFound);
        if (invoice.Status != InvoiceStatus.Draft)
        {
            throw new InvoiceException(InvoiceException.InvoiceNotDraft, $"Invoice {invoice.Number} is {invoice.Status}; void it instead.");
        }

        invoice.Discard();
        _invoices.Remove(invoice);
    }

    /// <summary>
    /// Make a draft invoice for one billing period of this room (ADR-26). The period starts on the area's collection day in the given
    /// month and ends the day before the next one. The draft holds:
    /// <list type="bullet">
    /// <item>every per-room and per-person charge (rent, internet, water by head) its kind of room pays, for the period ahead; on a move-in invoice only from
    /// <paramref name="movedInOn"/>, as a share of the period's days;</item>
    /// <item>metered usage since the last issued reading, up to the latest one, or up to the voided invoice's when the month is made again (ADR-54); a move-in invoice bills none and marks the reading on the move-in day as
    /// where the tenant's usage starts; the usage of the meters behind is taken off (ADR-61);</item>
    /// <item>every item waiting on the tab.</item>
    /// </list>
    /// A period's per-room and per-person charges are billed once. A room has one draft at a time (330), and a voided month is made again before a later one (331). A new draft for the same period replaces the old one; the owner's items on it go back
    /// to the tab first, and a move-in draft stays one.
    /// </summary>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in, 1 to 12.</param>
    /// <param name="movedInOn">For a move-in invoice, the day the tenant moved in, inside the period; null for a regular invoice, or to keep the day of the move-in draft this one replaces (ADR-55).</param>
    /// <param name="movingOut">True for the final invoice: the tenants leave, so it bills up to the latest reading even when the month was closed and voided (ADR-54).</param>
    /// <returns>The draft invoice.</returns>
    /// <exception cref="InvoiceException">A meter has no reading since the last invoice, or none on the move-in day
    /// (<see cref="InvoiceException.MissingReading"/>); a per-room charge has no price (<see cref="InvoiceException.PriceMissing"/>).</exception>
    public Invoice CreateInvoice(int year, int month, DateOnly? movedInOn = null, bool movingOut = false)
    {
        EnsureInUse();
        Invoice? oldDraft = _invoices.Find(invoice => invoice.Status == InvoiceStatus.Draft && invoice.Year == year && invoice.Month == month);
        movedInOn ??= oldDraft?.MovedInOn;
        DateOnly periodStart = new DateOnly(year, month, _area.CollectionDay);
        DateOnly periodEnd = periodStart.AddMonths(1).AddDays(-1);
        if (movedInOn < periodStart || movedInOn > periodEnd)
        {
            throw new InvoiceException(InvoiceException.MoveInOutsidePeriod, $"The period of {month}/{year} runs from {periodStart} to {periodEnd}.");
        }

        if (_invoices.Find(invoice => invoice.Status == InvoiceStatus.Draft && (invoice.Year, invoice.Month) != (year, month)) is { } waiting)
        {
            throw new InvoiceException(InvoiceException.DraftWaiting, $"{Code} still has a draft for {waiting.Month}/{waiting.Year}.");
        }

        if (movedInOn is null && MonthsToMakeAgain().Find(invoice => (invoice.Year, invoice.Month).CompareTo((year, month)) < 0) is { } voidedMonth)
        {
            throw new InvoiceException(
                InvoiceException.EarlierMonthVoided, $"{Code}: the invoice for {voidedMonth.Month}/{voidedMonth.Year} was voided; make it again first.");
        }

        if (oldDraft is not null)
        {
            oldDraft.Discard();
            _invoices.Remove(oldDraft);
        }

        List<Charge> billed = _invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).SelectMany(invoice => invoice.Items).ToList();
        List<Charge> items = PeriodCharges(movedInOn ?? periodStart, periodStart, periodEnd, billed);
        // the move-in of the tenant this month is for; what was measured before it was the empty room's or another tenant's
        DateOnly? livesHereSince = _invoices
            .Where(invoice => invoice.Status == InvoiceStatus.Issued && (invoice.Year, invoice.Month).CompareTo((year, month)) <= 0)
            .Max(invoice => invoice.MovedInOn);
        // the month was closed by the draft this one replaces (a final draft stays final), else by this tenant's voided invoices; not by a move-in mark
        List<MeterSegment> closed = SegmentsOf(oldDraft is null ? [] : [oldDraft]);
        if (closed.Count == 0 && !movingOut)
        {
            closed = SegmentsOf(_invoices.Where(invoice => invoice.Status == InvoiceStatus.Voided && invoice.Year == year && invoice.Month == month));
            closed.RemoveAll(segment => segment.To.ReadOn <= livesHereSince);
        }

        items.AddRange(MeteredItems(movedInOn, livesHereSince, billed, closed));
        items.AddRange(_charges.Where(item => item.Status == ChargeStatus.OnTab));

        Invoice draft = new Invoice(this, Guid.CreateVersion7(), year, month, movedInOn, _area.DueDays, items);
        _invoices.Add(draft);
        return draft;
    }

    // the usage on these invoices, without the move-in marks
    private static List<MeterSegment> SegmentsOf(IEnumerable<Invoice> invoices) =>
        invoices.SelectMany(invoice => invoice.Items).SelectMany(item => item.MeterSegments ?? []).Where(segment => segment.From != segment.To).ToList();

    // per-room and per-person charges from the first day to the end of the period, as a share of its days; a period is billed once
    private List<Charge> PeriodCharges(DateOnly from, DateOnly periodStart, DateOnly periodEnd, List<Charge> billed)
    {
        int days = periodEnd.DayNumber - from.DayNumber + 1;
        int periodDays = periodEnd.DayNumber - periodStart.DayNumber + 1;
        List<Charge> items = new List<Charge>();
        foreach (ChargeType type in _area.ChargeTypes.Where(type => type.Method is ChargeMethod.PerRoom or ChargeMethod.PerPerson && type.IsFor(Kind)))
        {
            int quantity = type.Method == ChargeMethod.PerPerson ? _residents.Count : 1;
            bool paid = billed.Exists(item =>
                item.ChargeTypeId == type.Id && item.AddedOn is null && item.StartOn >= periodStart && item.StartOn <= periodEnd);
            if (paid || quantity == 0)
            {
                continue;
            }

            decimal price = _prices.TryGetValue(type.Id, out decimal own) ? own
                : type.UnitPrice ?? throw new InvoiceException(InvoiceException.PriceMissing, $"{Code} has no price for {type.Code}.");
            items.Add(new Charge(
                Guid.CreateVersion7(), type.Id, type.Name, quantity * price * days / periodDays,
                startOn: from, endOn: periodEnd, quantity: quantity, unitPrice: price));
        }

        return items;
    }

    private List<Charge> MeteredItems(DateOnly? movedInOn, DateOnly? livesHereSince, List<Charge> billed, List<MeterSegment> closed)
    {
        List<Guid> missing = new List<Guid>();
        List<Charge> items = new List<Charge>();
        List<MeterSegment> issued = billed.SelectMany(item => item.MeterSegments ?? []).ToList();
        List<MeterSegment> closings = Closings(closed, issued);
        foreach (ChargeType type in _area.ChargeTypes.Where(type => type.Method == ChargeMethod.Metered))
        {
            // types are read on different days: the month closed on the day this type was read, or the last day of all for a type not on it
            List<MeterSegment> typeClosings = closings.Where(segment => GetMeter(segment.MeterId).ChargeTypeId == type.Id).ToList();
            List<MeterSegment> dayClosings = typeClosings.Count > 0 ? typeClosings : closings;
            DateOnly? closedOn = dayClosings.Count > 0 ? dayClosings.Max(segment => segment.To.ReadOn) : null;
            List<MeterSegment> segments = new List<MeterSegment>();
            foreach (Meter meter in _meters.Where(meter => meter.ChargeTypeId == type.Id))
            {
                if (movedInOn is { } day)
                {
                    if (meter.InstalledOn > day || meter.RetiredOn <= day)
                    {
                        continue;
                    }

                    // nothing to bill yet: the reading on the move-in day is where this tenant's usage starts
                    if (meter.Readings.LastOrDefault(reading => reading.ReadOn == day) is { } mark)
                    {
                        segments.Add(new MeterSegment(meter.Id, mark, mark));
                    }
                    else
                    {
                        missing.Add(meter.Id);
                    }

                    continue;
                }

                // taken out before this tenant moved in
                if (meter.RetiredOn <= livesHereSince)
                {
                    continue;
                }

                // installed once the month was closed: all its usage is a later month's
                if (meter.InstalledOn >= closedOn && !closed.Exists(segment => segment.MeterId == meter.Id))
                {
                    continue;
                }

                MeterReading to = closings.Where(segment => segment.MeterId == meter.Id)
                    .MaxBy(segment => (segment.To.ReadOn, segment.To.Value))?.To ?? meter.Readings[^1];
                MeterReading from = Baseline(meter, issued, to);
                if (to == from)
                {
                    if (meter.IsInUse)
                    {
                        missing.Add(meter.Id);
                    }

                    continue;
                }

                segments.Add(new MeterSegment(meter.Id, from, to));
            }

            if (segments.Count == 0)
            {
                continue;
            }

            DateOnly firstDay = segments.Min(segment => segment.From.ReadOn);
            DateOnly lastDay = segments.Max(segment => segment.To.ReadOn);
            List<MeterSegment> behind = SegmentsBehind(type.Id, firstDay, lastDay, issued, missing);
            int usage = segments.Sum(segment => segment.Usage) - behind.Sum(segment => segment.Usage);
            if (usage < 0)
            {
                throw new InvoiceException(
                    InvoiceException.MoreUsedBehind, $"{Code}: the meters behind show {-usage} {type.Unit} more than its own.", behind.Select(segment => segment.MeterId).ToList());
            }

            decimal unitPrice = type.UnitPrice!.Value;
            items.Add(new Charge(
                Guid.CreateVersion7(), type.Id, type.Name, usage * unitPrice,
                startOn: firstDay, endOn: lastDay,
                quantity: usage, unit: type.Unit, unitPrice: unitPrice, meterSegments: [.. segments, .. behind]));
        }

        if (missing.Count > 0)
        {
            List<string> behind = _area.Rooms.Where(room => room != this && room.Meters.Any(meter => missing.Contains(meter.Id))).Select(room => room.Code).ToList();
            string sameDay = behind.Count == 0 ? string.Empty : $" The meter of {string.Join(", ", behind)} is behind this room's: read both on the same day.";
            throw new InvoiceException(
                InvoiceException.MissingReading, $"{Code}: {missing.Count} meter(s) need a new reading before the invoice can be made.{sameDay}", missing);
        }

        return items;
    }

    // the meters of other rooms, in use or retired, whose usage this room's meter of the type counts too; the Application ring loads them
    private IEnumerable<Meter> MetersBehind(Guid chargeTypeId) =>
        _area.Rooms.SelectMany(room => room.Meters).Where(meter => meter.BehindRoomId == Id && meter.ChargeTypeId == chargeTypeId);

    // what the meters behind used over the same days; each must be read on the last day too, or the difference would be a guess. The first day
    // is the last one of the invoice before, so nothing is taken off twice; a meter put behind later starts at its last reading up to that day
    private List<MeterSegment> SegmentsBehind(Guid chargeTypeId, DateOnly firstDay, DateOnly lastDay, List<MeterSegment> issued, List<Guid> missing)
    {
        List<MeterSegment> segments = new List<MeterSegment>();
        foreach (Meter meter in MetersBehind(chargeTypeId).Where(meter => meter.InstalledOn <= lastDay && !(meter.RetiredOn <= firstDay)))
        {
            MeterReading? to = meter.Readings.LastOrDefault(reading => reading.ReadOn <= lastDay);
            if (to is null || (to.ReadOn < lastDay && !(meter.RetiredOn <= lastDay)))
            {
                missing.Add(meter.Id);
                continue;
            }

            MeterReading from = issued.Where(segment => segment.MeterId == meter.Id && segment.To.ReadOn == firstDay && meter.Readings.Contains(segment.To))
                    .MaxBy(segment => segment.To.Value)?.To
                ?? meter.Readings.LastOrDefault(reading => reading.ReadOn <= firstDay)
                ?? meter.Readings[0];
            segments.Add(new MeterSegment(meter.Id, from, to, Deducted: true));
        }

        return segments;
    }

    private Meter GetMeter(Guid meterId) =>
        _meters.Find(meter => meter.Id == meterId) ?? throw new InvoiceException(InvoiceException.MeterNotFound, meterIds: [meterId]);

    // the meter's usage on the drafts and issued invoices loaded, also those of the room it is behind
    private IEnumerable<MeterSegment> BilledSegments(Guid meterId) =>
        _invoices.Concat(_area.Rooms.Where(room => room.Id == GetMeter(meterId).BehindRoomId).SelectMany(room => room.Invoices))
            .Where(invoice => invoice.Status != InvoiceStatus.Voided)
            .SelectMany(invoice => invoice.Items)
            .SelectMany(item => item.MeterSegments ?? [])
            .Where(segment => segment.MeterId == meterId);

    // the voided invoices whose month is not billed again, oldest first (ADR-54); a month from before a later move-in was another tenant's
    private List<Invoice> MonthsToMakeAgain()
    {
        List<Invoice> issued = _invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).ToList();
        return _invoices.Where(invoice => invoice.Status == InvoiceStatus.Voided
                && !issued.Exists(other => other.MovedInOn is not null && (other.Year, other.Month).CompareTo((invoice.Year, invoice.Month)) > 0)
                && (LeavesAChargeOut(invoice, issued) || LeavesAGap(invoice, issued)))
            .OrderBy(invoice => (invoice.Year, invoice.Month))
            .ToList();
    }

    // the rent or another charge of the period itself is on no issued invoice of the month, and making the month again would still bill it
    private bool LeavesAChargeOut(Invoice voided, List<Invoice> issued)
    {
        List<Charge> billed = issued.Where(other => (other.Year, other.Month) == (voided.Year, voided.Month)).SelectMany(other => other.Items).ToList();
        return voided.Items.Any(item => item.AddedOn is null
            && !billed.Exists(other => other.AddedOn is null && other.ChargeTypeId == item.ChargeTypeId)
            && _area.ChargeTypes.Any(type => type.Id == item.ChargeTypeId && type.IsFor(Kind)
                && (type.Method == ChargeMethod.PerRoom || (type.Method == ChargeMethod.PerPerson && _residents.Count > 0))));
    }

    // usage nobody bills any more: an issued invoice starts where the voided one stopped, so the next one will not go back for it; usage
    // from before a move-in was another tenant's
    private bool LeavesAGap(Invoice voided, List<Invoice> issued)
    {
        List<MeterSegment> billed = issued.SelectMany(invoice => invoice.Items).SelectMany(item => item.MeterSegments ?? []).ToList();
        return Closings(SegmentsOf([voided]), billed)
            .Exists(gap => gap.Usage > 0
                && !issued.Exists(invoice => invoice.MovedInOn >= gap.To.ReadOn)
                && billed.Exists(later => later.MeterId == gap.MeterId && !later.From.IsBefore(gap.To)));
    }

    // a month is closed once (ADR-54): an invoice made again stops where the one before it stopped, unless that reading was removed or is
    // billed since
    private List<MeterSegment> Closings(List<MeterSegment> closed, List<MeterSegment> issued) =>
        closed.Where(segment => _meters.Exists(meter => meter.Id == segment.MeterId && meter.Readings.Contains(segment.To))
                && !issued.Exists(done => done.MeterId == segment.MeterId
                    && (done.To == segment.To || (done.From.IsBefore(segment.To) && segment.To.IsBefore(done.To)))))
            .ToList();

    // where usage on the meter starts: the newest reading already billed up to the closing one (a move-in mark included), else its first reading
    private static MeterReading Baseline(Meter meter, List<MeterSegment> issued, MeterReading closing) =>
        issued.Where(segment => segment.MeterId == meter.Id && !closing.IsBefore(segment.To))
            .MaxBy(segment => (segment.To.ReadOn, segment.To.Value))?.To
        ?? meter.Readings[0];
}
