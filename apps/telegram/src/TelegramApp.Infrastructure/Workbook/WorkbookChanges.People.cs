using System.Globalization;
using Housing.Api.Contracts;
using TelegramApp.Application;
using Cells = System.Collections.Generic.IReadOnlyDictionary<string, string>;

namespace TelegramApp.Infrastructure.Workbook;

// readings, tenants, a lease's end, residents and papers (APP-004, part 4a); new leases wait for part 4b
internal sealed partial class WorkbookChanges
{
    private const int VisibleDigits = 4;

    private static readonly (string Column, ContactKind Kind)[] ContactColumns = [("phone", ContactKind.Phone), ("zalo", ContactKind.Zalo), ("email", ContactKind.Email)];

    // what a tenant's card or lease says of them
    private static readonly string[] IdDetails = ["birth_date", "identity_number", "address"];

    private readonly List<(string Sheet, int Row, string Id)> _given = [];

    // tenants typed in this list, by their code; the service gives their id as they are saved
    private readonly Dictionary<string, string?> _newTenants = [];

    // the rooms of new leases: their residents wait with them
    private readonly HashSet<string> _waitingRooms = [];

    // the tenants the service keeps, by the code the workbook gives them
    private Dictionary<string, string> _tenantIds = [];

    private static string Masked(string number) =>
        new string('*', Math.Max(number.Length - VisibleDigits, VisibleDigits)) + (number.Length > VisibleDigits ? number[^VisibleDigits..] : string.Empty);

    private static string Cell(string day) => WorkbookFile.TextOf(DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture));

    // the id of the person a code names, read when the changes before it are saved; null when no one has that code
    private Func<string>? PersonId(string code)
    {
        if (code == _file.Word("Person", "Owner"))
        {
            return () => _ownerId?.ToString() ?? _all.Owner.Id;
        }

        if (_newTenants.TryGetValue(code, out _))
        {
            return () => _newTenants[code]!;
        }

        return _tenantIds.TryGetValue(code, out string? id) ? () => id : null;
    }

    // a removal saved among the others, where the order of the calls needs it
    private void RemovalFirst(string english, object[] values, Func<CancellationToken, Task> save) =>
        _others.Add(new WorkbookChange(new Phrase(english, values), true, save));

    private void ReadReadings()
    {
        // the readings after the first of each meter in use, oldest first, by room and charge type; those of other meters are not read
        Dictionary<string, List<MeterReading>> inUse = [];
        HashSet<string> old = [];
        foreach (Room room in _all.Rooms)
        {
            foreach (Meter meter in room.Meters)
            {
                List<MeterReading> readings = meter.Readings.Skip(1).ToList();
                if (room.HasRemovedOn || meter.HasRetiredOn)
                {
                    old.UnionWith(readings.Select(reading => Key(room.Code, meter.ChargeType, Cell(reading.ReadOn), WorkbookFile.TextOf(reading.Value))));
                }
                else
                {
                    inUse[Key(room.Code, meter.ChargeType)] = readings;
                }
            }
        }

        Sheet sheet = new Sheet(
            this, "readings", typed => Key(OldRoom(typed["room"]), OldType(Area(typed["room"]), typed["charge_type"]), typed["read_on"], typed["value"]),
            saved => Key(saved["room"], saved["charge_type"], saved["read_on"], saved["value"]), null,
            saved => old.Contains(Key(saved["room"], saved["charge_type"], saved["read_on"], saved["value"])));
        List<(string Meter, string Room, string Type, DateOnly Day, int Value)> added = [];
        foreach (Pair pair in sheet.Pairs.Where(pair => pair.Saved is null))
        {
            Cells typed = pair.Typed;
            if (sheet.Filled(pair, "room", "charge_type", "read_on", "value")
                & sheet.TryDay(pair, "read_on", out DateOnly? day) & sheet.TryWhole(pair, "value", out int value))
            {
                string room = typed["room"], type = typed["charge_type"];
                added.Add((Key(OldRoom(room), OldType(Area(room), type)), room, type, day!.Value, value));
            }
        }

        // only a meter's last readings can go, the newest first; one that goes with another on its day is a correction
        foreach (IGrouping<string, Cells> meter in sheet.Gone.GroupBy(gone => Key(gone["room"], gone["charge_type"])))
        {
            List<string> last = inUse.GetValueOrDefault(meter.Key, []).TakeLast(meter.Count()).Select(reading => Cell(reading.ReadOn)).ToList();
            string room = NewRoom(meter.First()["room"]), type = NewType(Area(meter.First()["room"]), meter.First()["charge_type"]);
            if (!meter.All(gone => last.Contains(gone["read_on"])))
            {
                foreach (Cells gone in meter)
                {
                    _problems.Add(new Phrase(FixedWords.ProblemNotLast, _file.Tab("readings"), room, type, Day(gone["read_on"])));
                }

                continue;
            }

            if (meter.Count() == 1 && added.FindIndex(reading => reading.Meter == meter.Key && reading.Day == Day(meter.First()["read_on"])) is int index and >= 0)
            {
                (_, _, _, DateOnly day, int value) = added[index];
                added.RemoveAt(index);
                Change(FixedWords.CorrectReading, [room, type, day, value], async cancellationToken =>
                {
                    await RemoveLast(room, type)(cancellationToken);
                    await Record(room, type, day, value)(cancellationToken);
                });
                continue;
            }

            foreach (Cells gone in meter.OrderByDescending(gone => gone["read_on"], StringComparer.Ordinal))
            {
                RemovalFirst(FixedWords.RemoveReading, [room, type, int.Parse(gone["value"], CultureInfo.InvariantCulture), Day(gone["read_on"])], RemoveLast(room, type));
            }
        }

        foreach ((_, string room, string type, DateOnly day, int value) in added.OrderBy(reading => reading.Meter, StringComparer.Ordinal).ThenBy(reading => reading.Day))
        {
            Change(FixedWords.RecordReading, [room, type, value, day], Record(room, type, day, value));
        }

        Func<CancellationToken, Task> Record(string room, string type, DateOnly day, int value) => cancellationToken => _invoices.RecordReadingAsync(
            new RecordReadingRequest { Room = room, ChargeType = type, ReadOn = Text(day), Value = value }, Owner, cancellationToken: cancellationToken).ResponseAsync;

        Func<CancellationToken, Task> RemoveLast(string room, string type) => cancellationToken => _invoices.RemoveLastReadingAsync(
            new RemoveLastReadingRequest { Room = room, ChargeType = type }, Owner, cancellationToken: cancellationToken).ResponseAsync;
    }

    private void ReadTenants()
    {
        _tenantIds = _rows.Of(SheetKeys.Tenants).ToDictionary(row => (string)row.Cells["code"]!, row => (string)row.Cells["id"]!);
        string tab = _file.Tab(SheetKeys.Tenants);
        Dictionary<string, int> codes = [];
        foreach ((int row, IReadOnlyDictionary<string, string> typed) in _file.Rows(SheetKeys.Tenants).Where(row => row.Value["code"].Length > 0))
        {
            if (!codes.TryAdd(typed["code"], row))
            {
                _problems.Add(new Phrase(FixedWords.ProblemTwice, tab, row, codes[typed["code"]]));
            }
        }

        Sheet sheet = new Sheet(this, SheetKeys.Tenants, typed => typed["id"], saved => saved["id"], null, _ => false);
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            string code = typed["code"], last = typed["last_name"], first = typed["first_name"];
            if (pair.Saved is not { } saved)
            {
                if (sheet.Filled(pair, "code", "last_name", "first_name"))
                {
                    int row = pair.Row;
                    _newTenants[code] = null;
                    Change(FixedWords.AddTenant, [code, last, first], async cancellationToken =>
                    {
                        Person tenant = await _people.AddTenantAsync(new AddTenantRequest { LastName = last, FirstName = first }, Owner, cancellationToken: cancellationToken);
                        _newTenants[code] = tenant.Id;
                        _given.Add((SheetKeys.Tenants, row, tenant.Id));
                    });
                    Contacts(pair, code, null, PersonId(code)!);
                }

                // kept for the new lease that will name them
                Waiting |= IdDetails.Any(column => typed[column].Length > 0);
                sheet.Fixed(pair, "other_contact");
                continue;
            }

            Person person = _all.Tenants.First(line => line.Tenant.Id == saved["id"]).Tenant;
            if ((Sheet.IsChanged(pair, "last_name") || Sheet.IsChanged(pair, "first_name")) && sheet.Filled(pair, "last_name", "first_name"))
            {
                Change(FixedWords.RenameTenant, [code, last, first], cancellationToken =>
                    _people.RenameAsync(new RenameRequest { PersonId = person.Id, LastName = last, FirstName = first }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            Contacts(pair, code, person, () => person.Id);
            if (person.Documents.Any(paper => paper.IdentityCard is not null || paper.Lease is not null))
            {
                // these come from their card or lease
                sheet.Fixed(pair, IdDetails);
            }
            else
            {
                Waiting |= IdDetails.Any(column => Sheet.IsChanged(pair, column));
            }

            sheet.Fixed(pair, "other_contact");
        }

        foreach (Cells gone in sheet.Gone)
        {
            Removal(FixedWords.RemoveTenant, [gone["code"], gone["last_name"], gone["first_name"]], cancellationToken =>
                _people.RemoveTenantAsync(new RemoveTenantRequest { TenantId = gone["id"] }, Owner, cancellationToken: cancellationToken).ResponseAsync);
        }
    }

    // a tenant's phone, Zalo and email, as the owner's
    private void Contacts(Pair pair, string code, Person? person, Func<string> personId)
    {
        foreach ((string column, ContactKind kind) in ContactColumns)
        {
            Document? document = person?.Documents.FirstOrDefault(paper => paper.ContactDetail?.Kind == kind);
            string value = pair.Typed[column], heading = _file.Heading(SheetKeys.Tenants, column);
            if (!Sheet.IsChanged(pair, column))
            {
                continue;
            }

            if (document is null)
            {
                Change(FixedWords.SetTenantContact, [code, heading, value], cancellationToken => _people.AddDocumentAsync(
                    new AddDocumentRequest { PersonId = personId(), ContactDetail = new ContactDetail { Kind = kind, Value = value } }, Owner,
                    cancellationToken: cancellationToken).ResponseAsync);
            }
            else if (value.Length == 0)
            {
                Removal(FixedWords.RemoveTenantContact, [code, heading, document.ContactDetail.Value], cancellationToken =>
                    _people.RemoveDocumentAsync(new RemoveDocumentRequest { DocumentId = document.Id }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }
            else
            {
                Change(FixedWords.SetTenantContact, [code, heading, value], cancellationToken =>
                    _people.ChangeContactAsync(new ChangeContactRequest { ContactId = document.Id, Value = value }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }
        }
    }

    private void ReadLeases()
    {
        Sheet sheet = new Sheet(this, "leases", typed => typed["id"], saved => saved["id"], null, saved => saved["ended_on"].Length > 0, "ended_on");
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            if (pair.Saved is not { } saved)
            {
                // a new lease: the bot will ask about each one (part 4b); until then nothing of it is lost
                Waiting = true;
                _waitingRooms.Add(typed["room"]);
                continue;
            }

            if ((Sheet.IsChanged(pair, "ended_on") || Sheet.IsChanged(pair, "end_reason"))
                && sheet.Filled(pair, "ended_on", "end_reason") & sheet.TryDay(pair, "ended_on", out DateOnly? day))
            {
                string reason = typed["end_reason"];
                Removal(FixedWords.EndLease, [saved["number"], day!.Value, reason], cancellationToken => _rooms.EndLeaseAsync(
                    new EndLeaseRequest { LeaseId = saved["id"], EndedOn = Text(day.Value), Reason = reason }, Owner, cancellationToken: cancellationToken).ResponseAsync);
            }

            sheet.Fixed(
                pair, "number", "room", "tenant", "others", "signed_on", "start_on", "contract_end_on", "monthly_rent", "deposit", "payment_day", "max_occupants", "terms");
        }

        foreach (Cells gone in sheet.Gone)
        {
            _problems.Add(new Phrase(FixedWords.ProblemLeaseGone, _file.Tab("leases"), gone["number"]));
        }
    }

    private void ReadResidents()
    {
        Sheet sheet = new Sheet(this, "residents", typed => Key(OldRoom(typed["room"]), typed["tenant"]), saved => Key(saved["room"], saved["tenant"]), null, _ => false);
        List<Cells> gone = [.. sheet.Gone];
        foreach (Pair pair in sheet.Pairs.Where(pair => pair.Saved is null))
        {
            string room = pair.Typed["room"], code = pair.Typed["tenant"];
            if (!sheet.Filled(pair, "room", "tenant") || !sheet.TryPerson(pair, "tenant", out Func<string>? id))
            {
                continue;
            }

            if (_waitingRooms.Contains(room))
            {
                Waiting = true;
                continue;
            }

            Cells? left = gone.Find(resident => resident["tenant"] == code);
            if (left is null)
            {
                Change(FixedWords.MoveIn, [code, room], MoveIn(id!, room));
                continue;
            }

            gone.Remove(left);
            Change(FixedWords.MoveTo, [code, NewRoom(left["room"]), room], async cancellationToken =>
            {
                await MoveOut(id!)(cancellationToken);
                await MoveIn(id!, room)(cancellationToken);
            });
        }

        foreach (Cells resident in gone)
        {
            string id = _tenantIds[resident["tenant"]];
            Removal(FixedWords.MoveOut, [resident["tenant"], NewRoom(resident["room"])], MoveOut(() => id));
        }

        Func<CancellationToken, Task> MoveIn(Func<string> id, string room) => cancellationToken =>
            _rooms.MoveTenantInAsync(new MoveTenantInRequest { TenantId = id(), Room = room }, Owner, cancellationToken: cancellationToken).ResponseAsync;

        Func<CancellationToken, Task> MoveOut(Func<string> id) => cancellationToken =>
            _rooms.MoveTenantOutAsync(new MoveTenantOutRequest { TenantId = id() }, Owner, cancellationToken: cancellationToken).ResponseAsync;
    }

    private void ReadCards()
    {
        Sheet sheet = new Sheet(this, "cards", typed => typed["id"], saved => saved["id"], null, _ => false);
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            if (pair.Saved is not null)
            {
                sheet.Fixed(
                    pair, "tenant", "number", "last_name", "first_name", "birth_date", "sex", "nationality", "place_of_origin", "place_of_residence", "issued_on", "expires_on");
                continue;
            }

            if (sheet.Filled(pair, "tenant", "number", "last_name", "first_name", "birth_date", "sex", "nationality", "place_of_origin", "place_of_residence", "issued_on")
                & sheet.TryDigits(pair, "number") & sheet.TryDay(pair, "birth_date", out DateOnly? birthDate) & sheet.TryDay(pair, "issued_on", out DateOnly? issuedOn)
                & sheet.TryDay(pair, "expires_on", out DateOnly? expiresOn) & sheet.TryPerson(pair, "tenant", out Func<string>? holder))
            {
                IdentityCard card = new IdentityCard
                {
                    Number = typed["number"],
                    LastName = typed["last_name"],
                    FirstName = typed["first_name"],
                    BirthDate = Text(birthDate!.Value),
                    Sex = typed["sex"],
                    Nationality = typed["nationality"],
                    PlaceOfOrigin = typed["place_of_origin"],
                    PlaceOfResidence = typed["place_of_residence"],
                    IssuedOn = Text(issuedOn!.Value),
                };
                if (expiresOn is { } expires)
                {
                    card.ExpiresOn = Text(expires);
                }

                int row = pair.Row;
                Change(FixedWords.AddCard, [typed["tenant"], Masked(card.Number)], async cancellationToken =>
                {
                    Document paper = await _people.AddDocumentAsync(
                        new AddDocumentRequest { PersonId = holder!(), IdentityCard = card }, Owner, cancellationToken: cancellationToken);
                    _given.Add(("cards", row, paper.Id));
                });
            }
        }

        foreach (Cells gone in sheet.Gone)
        {
            Removal(FixedWords.RemoveCard, [gone["tenant"], gone["number"]], RemovePaper(gone["id"]));
        }
    }

    private void ReadRegistrations()
    {
        Sheet sheet = new Sheet(this, "registrations", typed => typed["id"], saved => saved["id"], null, _ => false);
        string[] columns = ["tenant", "identity_number", "last_name", "first_name", "birth_date", "address", "start_on", "expires_on", "registered_by", "confirmed_on"];
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            if (pair.Saved is not null)
            {
                sheet.Fixed(pair, columns);
                continue;
            }

            if (sheet.Filled(pair, columns) & sheet.TryDigits(pair, "identity_number") & sheet.TryDay(pair, "birth_date", out DateOnly? birthDate)
                & sheet.TryDay(pair, "start_on", out DateOnly? startOn) & sheet.TryDay(pair, "expires_on", out DateOnly? expiresOn)
                & sheet.TryDay(pair, "confirmed_on", out DateOnly? confirmedOn) & sheet.TryPerson(pair, "tenant", out Func<string>? holder))
            {
                ResidenceRegistration registration = new ResidenceRegistration
                {
                    LastName = typed["last_name"],
                    FirstName = typed["first_name"],
                    IdentityNumber = typed["identity_number"],
                    BirthDate = Text(birthDate!.Value),
                    Address = typed["address"],
                    StartOn = Text(startOn!.Value),
                    ExpiresOn = Text(expiresOn!.Value),
                    RegisteredBy = typed["registered_by"],
                    ConfirmedOn = Text(confirmedOn!.Value),
                };
                int row = pair.Row;
                Change(FixedWords.AddRegistration, [typed["tenant"], startOn.Value, expiresOn.Value], async cancellationToken =>
                {
                    Document paper = await _people.AddDocumentAsync(
                        new AddDocumentRequest { PersonId = holder!(), ResidenceRegistration = registration }, Owner, cancellationToken: cancellationToken);
                    _given.Add(("registrations", row, paper.Id));
                });
            }
        }

        foreach (Cells gone in sheet.Gone)
        {
            Removal(FixedWords.RemoveRegistration, [gone["tenant"], Day(gone["start_on"]), Day(gone["expires_on"])], RemovePaper(gone["id"]));
        }
    }

    private Func<CancellationToken, Task> RemovePaper(string id) => cancellationToken =>
        _people.RemoveDocumentAsync(new RemoveDocumentRequest { DocumentId = id }, Owner, cancellationToken: cancellationToken).ResponseAsync;
}
