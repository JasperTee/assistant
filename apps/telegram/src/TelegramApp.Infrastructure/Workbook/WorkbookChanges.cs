using System.Globalization;
using Grpc.Core;
using Housing.Api.Contracts;
using TelegramApp.Application;
using Cells = System.Collections.Generic.IReadOnlyDictionary<string, string>;

namespace TelegramApp.Infrastructure.Workbook;

/// <summary>
/// What the owner changed on the sheets the app reads back: each difference from what the housing service keeps becomes one change, and a
/// cell that cannot be saved becomes a problem (APP-004, part 3).
/// </summary>
internal sealed partial class WorkbookChanges
{
    private readonly WorkbookFile _file;
    private readonly WorkbookFile? _last;
    private readonly Everything _all;
    private readonly WorkbookRows _rows;
    private readonly DateOnly _today;
    private readonly Rooms.RoomsClient _rooms;
    private readonly Invoices.InvoicesClient _invoices;
    private readonly People.PeopleClient _people;
    private readonly Tenancy.TenancyClient _tenancy;
    private readonly IHousingOwner _owners;
    private readonly bool _moveIns;
    private readonly List<Phrase> _problems = [];
    private readonly List<WorkbookChange> _others = [];
    private readonly List<List<WorkbookChange>> _removals = [];

    // codes changed in this list, both ways; later sheets name things by their new codes, the housing service by their old ones
    private readonly Dictionary<string, string> _areaOld = [];
    private readonly Dictionary<string, string> _areaNew = [];
    private readonly Dictionary<string, string> _roomOld = [];
    private readonly Dictionary<string, string> _roomNew = [];
    private readonly Dictionary<string, string> _typeOld = [];
    private readonly Dictionary<string, string> _typeNew = [];

    private Guid? _ownerId;

    /// <summary>Compare the workbook with what the housing service keeps.</summary>
    /// <param name="file">The workbook.</param>
    /// <param name="last">The hidden copy of what the app wrote last, which tells a changed code from a removal; null when there is none.</param>
    /// <param name="all">What the service keeps for the owner; null before the owner is added.</param>
    /// <param name="ownerId">The owner's id in the service; null before they are added.</param>
    /// <param name="today">The day a row that is gone is removed on.</param>
    /// <param name="housing">The calls to the service.</param>
    /// <param name="owners">Where the app keeps the owner's id once the service gives it.</param>
    /// <param name="moveIns">True once the owner turned the move-in rule on: a new lease moves its tenants in; until then it is only recorded.</param>
    /// <param name="zone">The owner's time zone.</param>
    public WorkbookChanges(
        WorkbookFile file, WorkbookFile? last, Everything? all, Guid? ownerId, DateOnly today, CallInvoker housing, IHousingOwner owners, bool moveIns, TimeZoneInfo zone)
    {
        _file = file;
        _last = last;
        _all = all ?? new Everything { Owner = new Person() };
        _ownerId = all is null ? null : ownerId;
        _today = today;
        _rooms = new Rooms.RoomsClient(housing);
        _invoices = new Invoices.InvoicesClient(housing);
        _people = new People.PeopleClient(housing);
        _tenancy = new Tenancy.TenancyClient(housing);
        _owners = owners;
        _moveIns = moveIns;
        _rows = new WorkbookRows(_all, file.Word, file.TenantCodes(), zone);
        ReadOwner();
        ReadAreas();
        ReadChargeTypes();
        ReadRooms();
        ReadPrices();
        ReadMeters();
        ReadReadings();
        ReadTenants();
        ReadLeases();
        ReadResidents();
        ReadCards();
        ReadRegistrations();
        Waiting |= _ownerDetailsWait || _detailsWait.Count > 0;
    }

    /// <summary>The cells to fix before anything is saved.</summary>
    public IReadOnlyList<Phrase> Problems => _problems;

    /// <summary>True when something typed cannot be saved yet and must not be lost: the workbook is left as it is.</summary>
    public bool Waiting { get; private set; }

    /// <summary>The ids the service gave to what was saved from a typed row, to write beside it; filled as the changes are saved.</summary>
    public IReadOnlyList<(string Sheet, int Row, string Id)> Given => _given;

    /// <summary>The changes in the order they are saved: what is added or changed first, then the removals, the last sheet's first.</summary>
    public IReadOnlyList<WorkbookChange> Changes => [.. _others, .. Enumerable.Reverse(_removals).SelectMany(removals => removals)];

    private Metadata Owner => new Metadata { { "owner-id", _ownerId?.ToString() ?? string.Empty } };

    private static string Key(params string[] parts) => string.Join('\n', parts);

    private static string Area(string room) => room.Split('_', 2)[0];

    private static string Code(string room) => room.Split('_', 2) is [_, string code] ? code : string.Empty;

    private static T Parse<T>(string value)
        where T : struct, Enum => Enum.Parse<T>(value);

    // the value of a fixed choice: the owner's word for it, or its own name where the workbook has no word
    private string? ValueOf<T>(string word)
        where T : struct, Enum =>
        _file.ValueOf(typeof(T).Name, word)
        ?? Enum.GetNames<T>().FirstOrDefault(name => name != "Unspecified" && string.Equals(name, word.Trim(), StringComparison.OrdinalIgnoreCase));

    private string OldArea(string area) => _areaOld.GetValueOrDefault(area, area);

    private string NewArea(string area) => _areaNew.GetValueOrDefault(area, area);

    private string OldRoom(string room) => _roomOld.TryGetValue(room, out string? old) ? old : $"{OldArea(Area(room))}_{Code(room)}";

    private string NewRoom(string room) => _roomNew.TryGetValue(room, out string? changed) ? changed : $"{NewArea(Area(room))}_{Code(room)}";

    private string OldType(string area, string code) => _typeOld.GetValueOrDefault(Key(area, code), code);

    private string NewType(string area, string code) => _typeNew.GetValueOrDefault(Key(area, code), code);

    private void Change(string english, object[] values, Func<CancellationToken, Task> save) => _others.Add(new WorkbookChange(new Phrase(english, values), false, save));

    private void Removal(string english, object[] values, Func<CancellationToken, Task> save) =>
        _removals[^1].Add(new WorkbookChange(new Phrase(english, values), true, save));

    private void ReadOwner()
    {
        _removals.Add([]);
        Dictionary<string, string> typed = _file.OwnerDetails();
        string tab = _file.Tab(SheetKeys.Owner);
        string last = typed["last_name"], first = typed["first_name"], phone = typed["phone"];
        if (_ownerId is null)
        {
            if (!Filled(["last_name", "first_name", "phone"]))
            {
                return;
            }

            Change(FixedWords.AddOwner, [last, first, phone], async cancellationToken =>
            {
                Person owner = await _people.AddOwnerAsync(new AddOwnerRequest { LastName = last, FirstName = first, Phone = phone }, cancellationToken: cancellationToken);
                _ownerId = Guid.Parse(owner.Id);
                await _owners.SaveAsync(_ownerId.Value, cancellationToken);
            });
            foreach ((string column, ContactKind kind) in new[] { ("zalo", ContactKind.Zalo), ("email", ContactKind.Email) })
            {
                if (typed[column].Length > 0)
                {
                    AddContact(column, kind, typed[column]);
                }
            }

            _ownerDetailsWait = IdDetails.Any(column => typed[column].Length > 0);
            return;
        }

        // what the owner typed since the app last wrote; nothing at all is taken as a wrong file
        Dictionary<string, string>? before = _last?.OwnerDetails();
        if (SheetKeys.OwnerReadBack.All(column => typed[column].Length == 0))
        {
            return;
        }

        Dictionary<string, object?> saved = _rows.Owner();
        bool Changed(string column, object? value) => typed[column] != WorkbookFile.TextOf(value) && (before is null || typed[column] != before[column]);
        if ((Changed("last_name", (string?)saved["last_name"]) || Changed("first_name", (string?)saved["first_name"])) && Filled(["last_name", "first_name"]))
        {
            Change(FixedWords.RenameOwner, [last, first], cancellationToken =>
                _people.RenameAsync(new RenameRequest { PersonId = _all.Owner.Id, LastName = last, FirstName = first }, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }

        foreach ((string column, ContactKind kind) in new[] { ("phone", ContactKind.Phone), ("zalo", ContactKind.Zalo), ("email", ContactKind.Email) })
        {
            Document? document = _all.Owner.Documents.FirstOrDefault(paper => paper.ContactDetail?.Kind == kind);
            string value = typed[column];
            if (!Changed(column, document?.ContactDetail.Value))
            {
                continue;
            }

            if (document is null)
            {
                AddContact(column, kind, value);
            }
            else if (value.Length == 0)
            {
                Removal(FixedWords.RemoveOwnerContact, [_file.Heading(SheetKeys.Owner, column), document.ContactDetail.Value], cancellationToken =>
                    _people.RemoveDocumentAsync(new RemoveDocumentRequest { DocumentId = document.Id }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }
            else
            {
                Change(FixedWords.SetOwnerContact, [_file.Heading(SheetKeys.Owner, column), value], cancellationToken =>
                    _people.ChangeContactAsync(new ChangeContactRequest { ContactId = document.Id, Value = value }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }
        }

        // kept for the next new lease, which prints them
        _ownerDetailsWait = IdDetails.Any(column => Changed(column, saved[column]));

        bool Filled(string[] columns)
        {
            foreach (string column in columns.Where(column => typed[column].Length == 0))
            {
                _problems.Add(new Phrase(FixedWords.ProblemOwner, tab, _file.Heading(SheetKeys.Owner, column)));
            }

            return columns.All(column => typed[column].Length > 0);
        }
    }

    private void AddContact(string column, ContactKind kind, string value) =>
        Change(FixedWords.SetOwnerContact, [_file.Heading(SheetKeys.Owner, column), value], cancellationToken => _people.AddDocumentAsync(
            new AddDocumentRequest { PersonId = _ownerId.ToString(), ContactDetail = new ContactDetail { Kind = kind, Value = value } }, Owner,
            cancellationToken: cancellationToken).ResponseAsync);

    private void ReadAreas()
    {
        Sheet sheet = new Sheet(this, "areas", typed => typed["code"], saved => saved["code"], "code", saved => saved["removed_on"].Length > 0, "removed_on");
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            string code = typed["code"];
            if (pair.Saved is not { } saved)
            {
                if (sheet.Filled(pair, "code", "name", "address", "collection_day", "due_days")
                    & sheet.TryWhole(pair, "collection_day", out int collectionDay) & sheet.TryWhole(pair, "due_days", out int dueDays))
                {
                    Change(FixedWords.AddArea, [code, typed["name"], typed["address"], collectionDay, dueDays], cancellationToken => _rooms.AddAreaAsync(
                        new AddAreaRequest { Code = code, Name = typed["name"], Address = typed["address"], CollectionDay = collectionDay, DueDays = dueDays },
                        Owner, cancellationToken: cancellationToken).ResponseAsync);
                }

                RemovedOn(sheet, pair, FixedWords.RemoveArea, code, RemoveArea);
                continue;
            }

            if (pair.CodeChanged)
            {
                string old = saved["code"];
                _areaOld[code] = old;
                _areaNew[old] = code;
                Change(FixedWords.ChangeAreaCode, [old, code], cancellationToken =>
                    _rooms.ChangeAreaCodeAsync(new ChangeAreaCodeRequest { Area = old, NewCode = code }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            if (Sheet.IsChanged(pair, "name") && sheet.Filled(pair, "name"))
            {
                Change(FixedWords.RenameArea, [code, typed["name"]], cancellationToken =>
                    _rooms.RenameAreaAsync(new RenameAreaRequest { Area = code, Name = typed["name"] }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            sheet.Fixed(pair, "address", "collection_day", "due_days");
            RemovedOn(sheet, pair, FixedWords.RemoveArea, code, RemoveArea);
        }

        foreach (Cells gone in sheet.Gone)
        {
            string code = NewArea(gone["code"]);
            Removal(FixedWords.RemoveArea, [code, _today], RemoveArea(code, _today));
        }

        Func<CancellationToken, Task> RemoveArea(string code, DateOnly day) => cancellationToken =>
            _rooms.RemoveAreaAsync(new RemoveAreaRequest { Area = code, RemovedOn = Text(day) }, Owner, cancellationToken: cancellationToken).ResponseAsync;
    }

    private void ReadChargeTypes()
    {
        HashSet<string> removedAreas = _all.Areas.Where(area => area.HasRemovedOn).Select(area => area.Code).ToHashSet();
        Sheet sheet = new Sheet(
            this, "charge_types", typed => Key(OldArea(typed["area"]), typed["code"]), saved => Key(saved["area"], saved["code"]), "code",
            saved => removedAreas.Contains(saved["area"]));
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            string area = typed["area"], code = typed["code"];
            if (pair.Saved is not { } saved)
            {
                if (sheet.Filled(pair, "area", "code", "name", "method")
                    & sheet.TryWord<ChargeMethod>(pair, "method", out string? method)
                    & sheet.TryAmount(pair, "unit_price", out decimal? price) & sheet.TryKinds(pair, out List<RoomKind> kinds))
                {
                    AddChargeTypeRequest request = new AddChargeTypeRequest { Area = area, Code = code, Name = typed["name"], Method = Parse<ChargeMethod>(method!) };
                    if (price is { } unitPrice)
                    {
                        request.UnitPrice = Text(unitPrice);
                    }

                    if (typed["unit"].Length > 0)
                    {
                        request.Unit = typed["unit"];
                    }

                    Change(FixedWords.AddChargeType, [area, code, typed["name"], typed["method"]], cancellationToken =>
                        _invoices.AddChargeTypeAsync(request, Owner, cancellationToken: cancellationToken).ResponseAsync);
                    if (kinds.Count > 0)
                    {
                        Limit(area, code, kinds);
                    }
                }

                continue;
            }

            if (pair.CodeChanged)
            {
                string old = saved["code"];
                _typeOld[Key(area, code)] = old;
                _typeNew[Key(saved["area"], old)] = code;
                Change(FixedWords.ChangeChargeTypeCode, [area, old, code], cancellationToken => _invoices.ChangeChargeTypeCodeAsync(
                    new ChangeChargeTypeCodeRequest { Area = area, ChargeType = old, NewCode = code }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            if (Sheet.IsChanged(pair, "name") && sheet.Filled(pair, "name"))
            {
                Change(FixedWords.RenameChargeType, [area, code, typed["name"]], cancellationToken => _invoices.RenameChargeTypeAsync(
                    new RenameChargeTypeRequest { Area = area, ChargeType = code, Name = typed["name"] }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            if (Sheet.IsChanged(pair, "unit_price") && sheet.TryAmount(pair, "unit_price", out decimal? newPrice))
            {
                ChangePriceRequest request = new ChangePriceRequest { Area = area, ChargeType = code };
                if (newPrice is { } unitPrice)
                {
                    request.UnitPrice = Text(unitPrice);
                }

                Change(newPrice is null ? FixedWords.ClearPrice : FixedWords.ChangePrice, newPrice is null ? [area, code] : [area, code, newPrice], cancellationToken =>
                    _invoices.ChangePriceAsync(request, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            if (Sheet.IsChanged(pair, "room_kinds") && sheet.TryKinds(pair, out List<RoomKind> newKinds) && !newKinds.Order().SequenceEqual(Kinds(saved["room_kinds"]).Order()))
            {
                Limit(area, code, newKinds);
            }

            if (Sheet.IsChanged(pair, "method") && ValueOf<ChargeMethod>(typed["method"]) != ValueOf<ChargeMethod>(saved["method"]))
            {
                sheet.Fixed(pair, "method");
            }

            sheet.Fixed(pair, "unit");
        }

        foreach (Cells gone in sheet.Gone)
        {
            string area = NewArea(gone["area"]), code = NewType(gone["area"], gone["code"]);
            Removal(FixedWords.RemoveChargeType, [area, code], cancellationToken => _invoices.RemoveChargeTypeAsync(
                new RemoveChargeTypeRequest { Area = area, ChargeType = code }, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }

        void Limit(string area, string code, List<RoomKind> kinds)
        {
            LimitChargeTypeRequest request = new LimitChargeTypeRequest { Area = area, ChargeType = code, RoomKinds = { kinds } };
            Change(
                kinds.Count == 0 ? FixedWords.ForEveryKind : FixedWords.LimitChargeType,
                kinds.Count == 0 ? [area, code] : [area, code, string.Join(", ", kinds.Select(kind => _file.Word(nameof(RoomKind), kind.ToString())))],
                cancellationToken => _invoices.LimitChargeTypeAsync(request, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }

        IEnumerable<RoomKind> Kinds(string words) => words.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(word => Parse<RoomKind>(ValueOf<RoomKind>(word)!));
    }

    private void ReadRooms()
    {
        Sheet sheet = new Sheet(
            this, "rooms", typed => Key(OldArea(typed["area"]), typed["code"]), saved => Key(saved["area"], saved["code"]), "code", saved => saved["removed_on"].Length > 0,
            "removed_on");
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            string room = $"{typed["area"]}_{typed["code"]}";
            if (pair.Saved is not { } saved)
            {
                if (sheet.Filled(pair, "area", "code", "name") & sheet.TryWord<RoomKind>(pair, "kind", out string? kind))
                {
                    AddRoomRequest request = new AddRoomRequest { Area = typed["area"], Code = typed["code"], Name = typed["name"] };
                    if (kind is not null)
                    {
                        request.Kind = Parse<RoomKind>(kind);
                    }

                    Change(FixedWords.AddRoom, [room, typed["name"], _file.Word(nameof(RoomKind), kind ?? nameof(RoomKind.Room))], cancellationToken =>
                        _rooms.AddRoomAsync(request, Owner, cancellationToken: cancellationToken).ResponseAsync);
                }

                RemovedOn(sheet, pair, FixedWords.RemoveRoom, room, RemoveRoom);
                continue;
            }

            if (pair.CodeChanged)
            {
                string old = $"{saved["area"]}_{saved["code"]}";
                _roomOld[room] = old;
                _roomNew[old] = room;
                string before = $"{typed["area"]}_{saved["code"]}";
                Change(FixedWords.ChangeRoomCode, [before, typed["code"]], cancellationToken =>
                    _rooms.ChangeRoomCodeAsync(new ChangeRoomCodeRequest { Room = before, NewCode = typed["code"] }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            if (Sheet.IsChanged(pair, "name") && sheet.Filled(pair, "name"))
            {
                Change(FixedWords.RenameRoom, [room, typed["name"]], cancellationToken =>
                    _rooms.RenameRoomAsync(new RenameRoomRequest { Room = room, Name = typed["name"] }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            if (Sheet.IsChanged(pair, "kind") && sheet.TryWord<RoomKind>(pair, "kind", out string? newKind)
                && (newKind ?? nameof(RoomKind.Room)) != ValueOf<RoomKind>(saved["kind"]))
            {
                RoomKind kind = Parse<RoomKind>(newKind ?? nameof(RoomKind.Room));
                Change(FixedWords.ChangeRoomKind, [room, _file.Word(nameof(RoomKind), kind.ToString())], cancellationToken =>
                    _rooms.ChangeRoomKindAsync(new ChangeRoomKindRequest { Room = room, Kind = kind }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            RemovedOn(sheet, pair, FixedWords.RemoveRoom, room, RemoveRoom);
        }

        foreach (Cells gone in sheet.Gone)
        {
            string room = NewRoom($"{gone["area"]}_{gone["code"]}");
            Removal(FixedWords.RemoveRoom, [room, _today], RemoveRoom(room, _today));
        }

        Func<CancellationToken, Task> RemoveRoom(string room, DateOnly day) => cancellationToken =>
            _rooms.RemoveRoomAsync(new RemoveRoomRequest { Room = room, RemovedOn = Text(day) }, Owner, cancellationToken: cancellationToken).ResponseAsync;
    }

    private void ReadPrices()
    {
        HashSet<string> removed = _all.Rooms.Where(room => room.HasRemovedOn).Select(room => room.Code).ToHashSet();
        Sheet sheet = new Sheet(
            this, "prices", typed => Key(OldRoom(typed["room"]), OldType(Area(typed["room"]), typed["charge_type"])), saved => Key(saved["room"], saved["charge_type"]),
            null, saved => removed.Contains(saved["room"]));
        foreach (Pair pair in sheet.Pairs)
        {
            string room = pair.Typed["room"], type = pair.Typed["charge_type"];
            if ((pair.Saved is null ? sheet.Filled(pair, "room", "charge_type", "price") : Sheet.IsChanged(pair, "price") && sheet.Filled(pair, "price"))
                && sheet.TryAmount(pair, "price", out decimal? price) && price is { } amount)
            {
                Change(FixedWords.SetRoomPrice, [room, type, amount], cancellationToken => _rooms.SetRoomPriceAsync(
                    new SetRoomPriceRequest { Room = room, ChargeType = type, Price = Text(amount) }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }
        }

        foreach (Cells gone in sheet.Gone)
        {
            string room = NewRoom(gone["room"]), type = NewType(Area(gone["room"]), gone["charge_type"]);
            Removal(FixedWords.RemoveRoomPrice, [room, type], cancellationToken => _rooms.RemoveRoomPriceAsync(
                new RemoveRoomPriceRequest { Room = room, ChargeType = type }, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }
    }

    private void ReadMeters()
    {
        HashSet<string> removed = _all.Rooms.Where(room => room.HasRemovedOn).Select(room => room.Code).ToHashSet();
        Sheet sheet = new Sheet(
            this, "meters", typed => Key(OldRoom(typed["room"]), OldType(Area(typed["room"]), typed["charge_type"]), typed["installed_on"]),
            saved => Key(saved["room"], saved["charge_type"], saved["installed_on"]), null, saved => removed.Contains(saved["room"]) || saved["retired_on"].Length > 0,
            "retired_on");
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            string room = typed["room"], type = typed["charge_type"], behind = typed["behind"];
            if (pair.Saved is not { } saved)
            {
                if (sheet.Filled(pair, "room", "charge_type", "installed_on", "start_value")
                    & sheet.TryDay(pair, "installed_on", out DateOnly? installedOn) & sheet.TryWhole(pair, "start_value", out int start))
                {
                    Change(FixedWords.AddMeter, [room, type, installedOn!.Value, start], cancellationToken => _invoices.AddMeterAsync(
                        new AddMeterRequest { Room = room, ChargeType = type, InstalledOn = Text(installedOn.Value), StartValue = start }, Owner,
                        cancellationToken: cancellationToken).ResponseAsync);
                    if (behind.Length > 0)
                    {
                        PutBehind(room, type, behind);
                    }
                }

                sheet.Fixed(pair, "retired_on");
                continue;
            }

            if (Sheet.IsChanged(pair, "behind") && (behind.Length == 0 ? string.Empty : OldRoom(behind)) != saved["behind"])
            {
                PutBehind(room, type, behind);
            }

            sheet.Fixed(pair, "start_value", "retired_on");
        }

        foreach (Cells gone in sheet.Gone)
        {
            string room = NewRoom(gone["room"]), type = NewType(Area(gone["room"]), gone["charge_type"]);
            Removal(FixedWords.RemoveMeter, [room, type, Day(gone["installed_on"])], cancellationToken => _invoices.RemoveMeterAsync(
                new RemoveMeterRequest { Room = room, ChargeType = type }, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }

        void PutBehind(string room, string type, string main)
        {
            PutMeterBehindRequest request = new PutMeterBehindRequest { Room = room, ChargeType = type };
            if (main.Length > 0)
            {
                request.MainRoom = main;
            }

            Change(main.Length > 0 ? FixedWords.PutMeterBehind : FixedWords.MeterBehindNone, main.Length > 0 ? [room, type, main] : [room, type], cancellationToken =>
                _invoices.PutMeterBehindAsync(request, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }
    }

    // a day removed typed on a row in use takes it out of use on that day
    private void RemovedOn(Sheet sheet, Pair pair, string english, string code, Func<string, DateOnly, Func<CancellationToken, Task>> remove)
    {
        if (pair.Typed["removed_on"].Length > 0 && Sheet.IsChanged(pair, "removed_on") && sheet.TryDay(pair, "removed_on", out DateOnly? day))
        {
            Removal(english, [code, day!.Value], remove(code, day.Value));
        }
    }

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Text(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    private static DateOnly Day(string text) => DateOnly.FromDateTime(DateTime.ParseExact(text, "s", CultureInfo.InvariantCulture));

    /// <summary>A typed row and the rows it is compared with.</summary>
    /// <param name="Row">Its number on the sheet.</param>
    /// <param name="Typed">What it holds now.</param>
    /// <param name="Saved">What the service keeps under its key; null when that is new.</param>
    /// <param name="Before">What the app last wrote under its key; null when it wrote none.</param>
    /// <param name="CodeChanged">True when it is a row the service keeps, with a new code.</param>
    private sealed record Pair(int Row, Cells Typed, Cells? Saved, Cells? Before, bool CodeChanged);

    /// <summary>
    /// One sheet: each typed row paired with the row the service keeps under the same key, or with none when it is new. Only what the owner
    /// changed since the app last wrote counts, so what changed through the chat meanwhile is not undone; a row whose code alone differs from
    /// the row the app wrote in the same place is the same row with a new code. A row the app wrote that the owner took away is gone, unless
    /// the whole sheet is empty, which is taken as a wrong file.
    /// </summary>
    private sealed class Sheet
    {
        private readonly WorkbookChanges _changes;
        private readonly string _name;
        private readonly string _tab;

        public Sheet(
            WorkbookChanges changes, string name, Func<Cells, string> typedKey, Func<Cells, string> savedKey, string? codeColumn, Func<Cells, bool> isOld,
            string? removedColumn = null)
        {
            _changes = changes;
            _name = name;
            _tab = changes._file.Tab(name);
            List<Cells> saved = changes._rows.Of(name).Select(row => (Cells)row.Cells.ToDictionary(cell => cell.Key, cell => WorkbookFile.TextOf(cell.Value))).ToList();
            Dictionary<string, Cells> savedByKey = saved.Where(row => !isOld(row)).GroupBy(savedKey).ToDictionary(group => group.Key, group => group.First());
            List<Cells> old = saved.Where(isOld).ToList();
            SortedDictionary<int, IReadOnlyDictionary<string, string>> last = changes._last?.Rows(name) ?? [];
            Dictionary<string, Cells> lastByKey = last.Values.Where(row => !IsOld(row)).GroupBy(savedKey).ToDictionary(group => group.Key, group => group.First());
            SortedDictionary<int, IReadOnlyDictionary<string, string>> rows = changes._file.Rows(name);
            HashSet<string> taken = [];
            Dictionary<string, int> seen = [];
            List<(int Row, Cells Typed, string Key)> unknown = [];
            foreach ((int row, IReadOnlyDictionary<string, string> typed) in rows)
            {
                // a row of something no longer in use, as the service keeps it, is not read
                if (IsOld(typed))
                {
                    continue;
                }

                string key = typedKey(typed);
                if (key.Length == 0)
                {
                    // a new row of a sheet keyed by the hidden id the service gives
                    unknown.Add((row, typed, key));
                    continue;
                }

                if (seen.TryGetValue(key, out int earlier))
                {
                    changes._problems.Add(new Phrase(FixedWords.ProblemTwice, _tab, row, earlier));
                    continue;
                }

                seen[key] = row;
                Cells? before = lastByKey.GetValueOrDefault(key);
                if (savedByKey.TryGetValue(key, out Cells? match))
                {
                    taken.Add(key);
                }

                if (before is not null && before.SequenceEqual(typed))
                {
                    // as the app wrote it: nothing the owner changed
                    continue;
                }

                if (match is not null)
                {
                    Pairs.Add(new Pair(row, typed, match, before, false));
                }
                else if (removedColumn is not null && typed[removedColumn].Length == 0 && last.TryGetValue(row, out IReadOnlyDictionary<string, string>? lastRow)
                    && lastRow[removedColumn].Length > 0 && savedKey(lastRow) == key && IsOld(lastRow))
                {
                    // its day removed cleared: that cannot be undone
                    changes._problems.Add(new Phrase(FixedWords.ProblemUndo, _tab, row, changes._file.Heading(name, removedColumn)));
                }
                else
                {
                    unknown.Add((row, typed, key));
                }
            }

            foreach ((int row, Cells typed, string key) in unknown)
            {
                Cells? before = codeColumn is not null && key.Length > 0 && last.TryGetValue(row, out IReadOnlyDictionary<string, string>? lastRow) ? lastRow : null;
                string? oldKey = before is null ? null : savedKey(before);
                if (before is not null && oldKey is not null && savedByKey.TryGetValue(oldKey, out Cells? match) && !taken.Contains(oldKey)
                    && typedKey(new Dictionary<string, string>(typed) { [codeColumn!] = before[codeColumn!] }) == oldKey)
                {
                    taken.Add(oldKey);
                    Pairs.Add(new Pair(row, typed, match, before, true));
                }
                else
                {
                    Pairs.Add(new Pair(row, typed, null, key.Length == 0 ? null : lastByKey.GetValueOrDefault(key), false));
                }
            }

            Pairs.Sort((left, right) => left.Row.CompareTo(right.Row));
            Gone = rows.Count == 0 ? [] : savedByKey.Where(pair => !taken.Contains(pair.Key) && lastByKey.ContainsKey(pair.Key)).Select(pair => pair.Value).ToList();
            changes._removals.Add([]);

            bool IsOld(Cells row) => old.Exists(oldRow => oldRow.All(cell => row[cell.Key] == cell.Value));
        }

        public List<Pair> Pairs { get; } = [];

        public IReadOnlyList<Cells> Gone { get; }

        /// <summary>Whether the owner changed a cell: it differs from what the service keeps and from what the app last wrote.</summary>
        public static bool IsChanged(Pair pair, string column) =>
            pair.Typed[column] != (pair.Saved?[column] ?? string.Empty) && (pair.Before is null || pair.Typed[column] != pair.Before[column]);

        public bool Filled(Pair pair, params string[] columns)
        {
            foreach (string column in columns.Where(column => pair.Typed[column].Length == 0))
            {
                _changes._problems.Add(new Phrase(FixedWords.ProblemMissing, _tab, pair.Row, Heading(column)));
            }

            return columns.All(column => pair.Typed[column].Length > 0);
        }

        // a value the service cannot change
        public void Fixed(Pair pair, params string[] columns)
        {
            foreach (string column in columns.Where(column => IsChanged(pair, column)))
            {
                _changes._problems.Add(new Phrase(FixedWords.ProblemFixed, _tab, pair.Row, Heading(column)));
            }
        }

        public bool TryWhole(Pair pair, string column, out int value)
        {
            value = 0;
            return pair.Typed[column].Length == 0
                || (int.TryParse(pair.Typed[column], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0)
                || NotUnderstood(pair, column);
        }

        public bool TryAmount(Pair pair, string column, out decimal? value)
        {
            value = null;
            if (pair.Typed[column].Length == 0)
            {
                return true;
            }

            if (decimal.TryParse(pair.Typed[column], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal amount) && amount >= 0)
            {
                value = amount;
                return true;
            }

            return NotUnderstood(pair, column);
        }

        public bool TryDay(Pair pair, string column, out DateOnly? value)
        {
            value = null;
            if (pair.Typed[column].Length == 0)
            {
                return true;
            }

            if (DateTime.TryParseExact(pair.Typed[column], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime moment))
            {
                value = DateOnly.FromDateTime(moment);
                return true;
            }

            return NotUnderstood(pair, column);
        }

        // an ID number: digits only, never the masked one the app shows
        public bool TryDigits(Pair pair, string column) =>
            pair.Typed[column].Length == 0 || pair.Typed[column].All(char.IsAsciiDigit) || NotUnderstood(pair, column);

        // the person a code names: a tenant, one typed in this list, or the owner
        public bool TryPerson(Pair pair, string column, out Func<string>? id)
        {
            id = pair.Typed[column].Length == 0 ? null : _changes.PersonId(pair.Typed[column]);
            if (pair.Typed[column].Length == 0 || id is not null)
            {
                return true;
            }

            _changes._problems.Add(new Phrase(FixedWords.ProblemNoTenant, _tab, pair.Row, Heading(column), pair.Typed[column]));
            return false;
        }

        public bool TryWord<T>(Pair pair, string column, out string? value)
            where T : struct, Enum
        {
            value = pair.Typed[column].Length == 0 ? null : _changes.ValueOf<T>(pair.Typed[column]);
            return pair.Typed[column].Length == 0 || value is not null || NotUnderstood(pair, column);
        }

        public bool TryKinds(Pair pair, out List<RoomKind> kinds)
        {
            List<string?> values = pair.Typed["room_kinds"].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(_changes.ValueOf<RoomKind>).ToList();
            kinds = values.OfType<string>().Select(Parse<RoomKind>).Distinct().ToList();
            return values.All(value => value is not null) || NotUnderstood(pair, "room_kinds");
        }

        private string Heading(string column) => _changes._file.Heading(_name, column);

        private bool NotUnderstood(Pair pair, string column)
        {
            _changes._problems.Add(new Phrase(FixedWords.ProblemNotUnderstood, _tab, pair.Row, Heading(column), pair.Typed[column]));
            return false;
        }
    }
}
