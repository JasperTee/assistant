using System.Globalization;
using System.Security.Cryptography;
using Google.Protobuf;
using Grpc.Core;
using Housing.Api.Contracts;
using TelegramApp.Application;

namespace TelegramApp.Infrastructure.Bills;

/// <summary>
/// The month's bills through the housing service (APP-005, part 1). A room is billed for the month after its last issued invoice; with
/// none issued yet, for the period that starts on the area's collection day nearest the reading. A room with a draft has it made again.
/// </summary>
/// <param name="housing">The calls to the housing service.</param>
/// <param name="owners">The owner's id in the housing service.</param>
public sealed class HousingBilling(CallInvoker housing, IHousingOwner owners) : IBilling
{
    private readonly Queries.QueriesClient _queries = new Queries.QueriesClient(housing);
    private readonly Billing.BillingClient _billing = new Billing.BillingClient(housing);
    private readonly Invoices.InvoicesClient _invoices = new Invoices.InvoicesClient(housing);
    private readonly Rooms.RoomsClient _rooms = new Rooms.RoomsClient(housing);

    /// <inheritdoc/>
    public async Task<string> RoomsAsync(CancellationToken cancellationToken)
    {
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return string.Empty;
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        List<string> lines = [];
        foreach (Area area in all.Areas.Where(area => !area.HasRemovedOn).OrderBy(area => area.Code, StringComparer.Ordinal))
        {
            lines.Add($"{area.Code} charge types: {string.Join(", ", area.ChargeTypes.Select(type => $"{type.Code} ({type.Name})"))}");
            lines.AddRange(InUse(all, area).Select(room => $"{room.Code}: {string.Join(", ", Meters(room).Select(meter => meter.ChargeType))}"));
        }

        return string.Join('\n', lines);
    }

    /// <inheritdoc/>
    public async Task<DraftList> RecordAsync(IReadOnlyList<GivenReading> readings, DateOnly readOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readings);
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return Problem(new Phrase(FixedWords.BillNoOwner));
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        List<Phrase> problems = [];
        Dictionary<Room, List<(string Type, int Value)>> byRoom = [];
        foreach (GivenReading reading in readings)
        {
            string type = reading.ChargeType.Trim().ToUpperInvariant();
            if (RoomOf(all, reading.Room) is not { } room)
            {
                problems.Add(new Phrase(FixedWords.ProblemNoRoom, reading.Room.Trim()));
            }
            else if (!Meters(room).Any(meter => meter.ChargeType == type))
            {
                problems.Add(new Phrase(FixedWords.ProblemNoMeter, room.Code, type));
            }
            else if (!int.TryParse(reading.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            {
                problems.Add(new Phrase(FixedWords.ProblemReading, room.Code, type, reading.Value.Trim()));
            }
            else
            {
                byRoom.TryAdd(room, []);
                byRoom[room].RemoveAll(line => line.Type == type);
                byRoom[room].Add((type, value));
            }
        }

        if (problems.Count > 0)
        {
            return Problem([.. problems]);
        }

        Metadata owner = Owner(ownerId);
        Dictionary<string, ShownDraft> shown = [];
        SortedSet<string> waiting = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            // a room with a draft: its readings corrected and the draft made again, a move-in draft staying one
            foreach ((Room room, List<(string Type, int Value)> lines) in byRoom.Where(pair => DraftOf(pair.Key) is not null))
            {
                Invoice draft = DraftOf(room)!;
                await _invoices.RemoveDraftAsync(new RemoveDraftRequest { Room = room.Code, Year = draft.Year, Month = draft.Month }, owner, cancellationToken: cancellationToken);
                foreach ((string type, int value) in lines)
                {
                    if (LastReading(room, type) is { } last && draft.Items.SelectMany(item => item.MeterSegments).Any(segment => segment.To.Equals(last)))
                    {
                        await _invoices.RemoveLastReadingAsync(new RemoveLastReadingRequest { Room = room.Code, ChargeType = type }, owner, cancellationToken: cancellationToken);
                    }

                    await _invoices.RecordReadingAsync(
                        new RecordReadingRequest { Room = room.Code, ChargeType = type, ReadOn = Text(readOn), Value = value }, owner, cancellationToken: cancellationToken);
                }

                CreateInvoiceRequest again = new CreateInvoiceRequest { Room = room.Code, Year = draft.Year, Month = draft.Month };
                if (draft.HasMovedInOn)
                {
                    again.MovedInOn = draft.MovedInOn;
                }

                shown[room.Code] = Show(room.Code, await _invoices.CreateInvoiceAsync(again, owner, cancellationToken: cancellationToken));
            }

            // the others by area and month, in one call each
            foreach (IGrouping<(string Area, int Year, int Month), Room> group in byRoom.Keys.Where(room => DraftOf(room) is null).GroupBy(room => MonthOf(all, room, readOn)))
            {
                BillAreaRequest request = new BillAreaRequest { Area = group.Key.Area, Year = group.Key.Year, Month = group.Key.Month, ReadOn = Text(readOn) };
                request.Rooms.AddRange(group.Select(room => new RoomLines
                {
                    Room = Code(room.Code),
                    Lines = { byRoom[room].Select(line => new BillLine { ChargeType = line.Type, Value = line.Value.ToString(CultureInfo.InvariantCulture) }) },
                }));
                AreaBill bill = await _billing.BillAreaAsync(request, owner, cancellationToken: cancellationToken);
                foreach (RoomInvoice draft in bill.Drafts)
                {
                    shown[draft.Room] = Show(draft.Room, draft.Invoice);
                }

                waiting.UnionWith(bill.NoData);
            }
        }
        catch (RpcException refused) when (!cancellationToken.IsCancellationRequested)
        {
            return new DraftList([new Phrase(FixedWords.BillRefused, refused.Status.Detail)], [], Sorted(shown), []);
        }

        return new DraftList([], [], Sorted(shown), [.. waiting]);
    }

    /// <inheritdoc/>
    public async Task<DraftList> AddChargeAsync(GivenCharge charge, DateOnly addedOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(charge);
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return Problem(new Phrase(FixedWords.BillNoOwner));
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        string type = charge.ChargeType.Trim().ToUpperInvariant();
        decimal amount = 0;
        if (RoomOf(all, charge.Room) is not { } room)
        {
            return Problem(new Phrase(FixedWords.ProblemNoRoom, charge.Room.Trim()));
        }

        if (!AreaOf(all, room).ChargeTypes.Any(item => item.Code == type))
        {
            return Problem(new Phrase(FixedWords.ProblemNoChargeType, room.Code, type));
        }

        if (charge.Amount is { } given && !decimal.TryParse(given.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
        {
            return Problem(new Phrase(FixedWords.ProblemAmount, room.Code, type, given.Trim()));
        }

        AddChargeRequest request = new AddChargeRequest { Room = room.Code, ChargeType = type, AddedOn = Text(addedOn) };
        if (charge.Amount is not null)
        {
            request.Amount = amount.ToString(CultureInfo.InvariantCulture);
        }

        if (charge.Note?.Trim() is { Length: > 0 } note)
        {
            request.Note = note;
        }

        Metadata owner = Owner(ownerId);
        try
        {
            Charge added = await _rooms.AddChargeAsync(request, owner, cancellationToken: cancellationToken);
            if (DraftOf(room) is not { } draft)
            {
                return new DraftList([], [new Phrase(FixedWords.ChargeAdded, room.Code, added.Name, Number(added.Amount))], [], []);
            }

            // the same month made again takes in the tab, and a move-in draft stays one
            Invoice made = await _invoices.CreateInvoiceAsync(
                new CreateInvoiceRequest { Room = room.Code, Year = draft.Year, Month = draft.Month }, owner, cancellationToken: cancellationToken);
            return new DraftList([], [], [Show(room.Code, made)], []);
        }
        catch (RpcException refused) when (!cancellationToken.IsCancellationRequested)
        {
            return Problem(new Phrase(FixedWords.BillRefused, refused.Status.Detail));
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Phrase>> CollectionDayAsync(DateOnly today, CancellationToken cancellationToken)
    {
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return [];
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        return [.. from area in all.Areas
                   where !area.HasRemovedOn && CollectionDay(area, today.Year, today.Month) == today
                   let lived = InUse(all, area).Where(room => all.Tenants.Any(line => line.Room == room.Code)).Select(room => room.Code).ToList()
                   where lived.Count > 0
                   orderby area.Code
                   select new Phrase(FixedWords.CollectionDay, area.Code, string.Join(", ", lived))];
    }

    /// <inheritdoc/>
    public async Task<DraftList> DraftsAsync(CancellationToken cancellationToken)
    {
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return new DraftList([], [], [], []);
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        return new DraftList([], [], Drafts(all), []);
    }

    /// <inheritdoc/>
    public async Task<IssuedList> IssueAsync(IReadOnlyList<ShownDraft> drafts, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(drafts);
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return new IssuedList([], Problem(new Phrase(FixedWords.BillNoOwner)), []);
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        Dictionary<string, ShownDraft> now = Drafts(all).ToDictionary(draft => draft.Room);
        if (drafts.Any(draft => !now.TryGetValue(draft.Room, out ShownDraft? current) || current.Fingerprint != draft.Fingerprint))
        {
            return new IssuedList([], new DraftList([], [], [.. now.Values.OrderBy(draft => draft.Room, StringComparer.Ordinal)], []), []);
        }

        List<Phrase> issued = [];
        List<IssuedInvoice> invoices = [];
        try
        {
            foreach (ShownDraft draft in drafts.OrderBy(draft => draft.Room, StringComparer.Ordinal))
            {
                Invoice invoice = await _invoices.IssueInvoiceAsync(
                    new IssueInvoiceRequest { Room = draft.Room, Year = draft.Year, Month = draft.Month, IssuedOn = Text(issuedOn) }, Owner(ownerId), cancellationToken: cancellationToken);
                issued.Add(new Phrase(FixedWords.IssuedLine, draft.Room, invoice.Number, Number(invoice.Total), Day(invoice.DueOn)));
                invoices.Add(Printed(all, draft.Room, invoice));
            }
        }
        catch (RpcException refused) when (!cancellationToken.IsCancellationRequested)
        {
            return new IssuedList(issued, Problem(new Phrase(FixedWords.BillRefused, refused.Status.Detail)), invoices);
        }

        return new IssuedList(issued, null, invoices);
    }

    /// <inheritdoc/>
    public async Task<IssuedInvoice?> InvoiceAsync(string numberOrRoom, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(numberOrRoom);
        if (await owners.GetAsync(cancellationToken) is not { } ownerId)
        {
            return null;
        }

        Everything all = await EverythingAsync(ownerId, cancellationToken);
        string wanted = numberOrRoom.Trim();
        (Room Room, Invoice Invoice)? found = all.Rooms
            .SelectMany(room => room.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).Select(invoice => (Room: room, Invoice: invoice)))
            .Where(pair => pair.Invoice.Number == wanted || string.Equals(pair.Room.Code, wanted, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(pair => pair.Invoice.IssuedOn, StringComparer.Ordinal).ThenByDescending(pair => pair.Invoice.Number, StringComparer.Ordinal)
            .Select(pair => ((Room, Invoice)?)pair).FirstOrDefault();
        return found is { } pair ? Printed(all, pair.Room.Code, pair.Invoice) : null;
    }

    /// <inheritdoc/>
    public async Task RecordImageAsync(string number, SavedImage image, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        Guid ownerId = await owners.GetAsync(cancellationToken) ?? throw new InvalidOperationException("The owner is not added yet.");
        await _invoices.RecordImageAsync(new RecordImageRequest { Number = number, FileName = image.FileName, Path = image.Path }, Owner(ownerId), cancellationToken: cancellationToken);
    }

    // what the image shows: the area's name, the room and number, the days, each item and the total; no person, no bank details
    private static IssuedInvoice Printed(Everything all, string room, Invoice invoice)
    {
        string title = all.Areas.FirstOrDefault(area => area.Code == AreaCode(room))?.Name is { Length: > 0 } name ? name : AreaCode(room);
        List<Phrase> lines =
        [
            new Phrase(FixedWords.ImageRoom, room, invoice.Number),
            new Phrase(FixedWords.ImageDays, Day(invoice.IssuedOn), Day(invoice.DueOn)),
            .. invoice.Items.Select(Item),
            new Phrase(FixedWords.DraftTotal, Number(invoice.Total)),
        ];
        return new IssuedInvoice(invoice.Number, title, lines);
    }

    private static DraftList Problem(params Phrase[] problems) => new DraftList(problems, [], [], []);

    private static Metadata Owner(Guid ownerId) => new Metadata { { "owner-id", ownerId.ToString() } };

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static decimal Number(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string AreaCode(string room) => room.Split('_', 2)[0];

    private static string Code(string room) => room.Split('_', 2) is [_, string code] ? code : room;

    private static Area AreaOf(Everything all, Room room) => all.Areas.First(area => area.Code == AreaCode(room.Code));

    private static IEnumerable<Room> InUse(Everything all, Area area) =>
        all.Rooms.Where(room => !room.HasRemovedOn && AreaCode(room.Code) == area.Code).OrderBy(room => room.Code, StringComparer.Ordinal);

    private static Room? RoomOf(Everything all, string code) =>
        all.Rooms.FirstOrDefault(room => !room.HasRemovedOn && string.Equals(room.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<Meter> Meters(Room room) => room.Meters.Where(meter => !meter.HasRetiredOn).OrderBy(meter => meter.ChargeType, StringComparer.Ordinal);

    private static Invoice? DraftOf(Room room) => room.Invoices.FirstOrDefault(invoice => invoice.Status == InvoiceStatus.Draft);

    private static MeterReading? LastReading(Room room, string type) =>
        Meters(room).FirstOrDefault(meter => meter.ChargeType == type)?.Readings.MaxBy(reading => (reading.ReadOn, reading.Value));

    private static List<ShownDraft> Sorted(Dictionary<string, ShownDraft> shown) => [.. shown.Values.OrderBy(draft => draft.Room, StringComparer.Ordinal)];

    private static List<ShownDraft> Drafts(Everything all) =>
        [.. all.Rooms.Where(room => DraftOf(room) is not null).OrderBy(room => room.Code, StringComparer.Ordinal).Select(room => Show(room.Code, DraftOf(room)!))];

    // the month after the room's last issued invoice; with none, the period starting on the collection day nearest the day read
    private static (string Area, int Year, int Month) MonthOf(Everything all, Room room, DateOnly readOn)
    {
        Area area = AreaOf(all, room);
        if (room.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued).Select(invoice => new DateOnly(invoice.Year, invoice.Month, 1)).DefaultIfEmpty().Max() is { Year: > 1 } last)
        {
            DateOnly next = last.AddMonths(1);
            return (area.Code, next.Year, next.Month);
        }

        DateOnly nearest = Enumerable.Range(-1, 3).Select(shift => readOn.AddMonths(shift)).Select(month => CollectionDay(area, month.Year, month.Month))
            .MinBy(day => Math.Abs(day.DayNumber - readOn.DayNumber));
        return (area.Code, nearest.Year, nearest.Month);
    }

    private static DateOnly CollectionDay(Area area, int year, int month) => new DateOnly(year, month, Math.Min(area.CollectionDay, DateTime.DaysInMonth(year, month)));

    // what the owner reads: the room and month, each item, the total; and what tells whether it changed, whatever order the items come in
    private static ShownDraft Show(string room, Invoice draft)
    {
        Phrase header = draft.HasMovedInOn
            ? new Phrase(FixedWords.DraftMoveInHeader, room, Day(draft.MovedInOn))
            : new Phrase(FixedWords.DraftHeader, room, draft.Month, draft.Year);
        List<Phrase> lines = [header, .. draft.Items.Select(Item), new Phrase(FixedWords.DraftTotal, Number(draft.Total))];
        IEnumerable<string> parts = draft.Items.Select(item => Convert.ToHexString(item.ToByteArray())).Order(StringComparer.Ordinal)
            .Prepend($"{draft.Year}-{draft.Month}-{draft.MovedInOn}-{draft.Total}");
        string fingerprint = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', parts))));
        return new ShownDraft(room, draft.Year, draft.Month, lines, fingerprint);
    }

    private static Phrase Item(Charge charge)
    {
        decimal amount = Number(charge.Amount);
        if (charge.MeterSegments.Count > 0 && charge.HasQuantity && charge.HasUnitPrice)
        {
            string own = string.Join(" + ", charge.MeterSegments.Where(segment => !segment.Deducted).Select(Between));
            string taken = string.Concat(charge.MeterSegments.Where(segment => segment.Deducted).Select(segment => $" - ({Between(segment)})"));
            return new Phrase(FixedWords.ItemMetered, charge.Name, own + taken, Number(charge.Quantity), charge.Unit, Number(charge.UnitPrice), amount);
        }

        if (charge.HasStartOn && charge.HasEndOn && charge.HasQuantity && charge.HasUnitPrice)
        {
            return new Phrase(FixedWords.ItemDays, charge.Name, Day(charge.StartOn), Day(charge.EndOn), Number(charge.Quantity), charge.Unit, Number(charge.UnitPrice), amount);
        }

        return charge.HasNote ? new Phrase(FixedWords.ItemNoted, charge.Name, charge.Note, amount) : new Phrase(FixedWords.ItemPlain, charge.Name, amount);

        static string Between(MeterSegment segment) => $"{segment.From.Value} → {segment.To.Value}";
    }

    private async Task<Everything> EverythingAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await _queries.GetEverythingAsync(new Google.Protobuf.WellKnownTypes.Empty(), Owner(ownerId), cancellationToken: cancellationToken);
}
