using System.Globalization;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Workbook;

/// <summary>What the housing service keeps for the owner, as the rows of the workbook: codes, numbers and names in place of ids (ADR-59).</summary>
internal sealed class WorkbookRows
{
    private const int VisibleDigits = 4;

    private readonly Everything _all;
    private readonly Func<string, string, string> _word;
    private readonly TimeZoneInfo _zone;
    private readonly Dictionary<string, string> _codes;

    /// <summary>Take everything the service keeps.</summary>
    /// <param name="all">The service's answer.</param>
    /// <param name="word">What the workbook calls a value of a fixed choice.</param>
    /// <param name="tenantCodes">The codes the workbook already gives to tenants, by their id.</param>
    /// <param name="zone">The owner's time zone.</param>
    public WorkbookRows(Everything all, Func<string, string, string> word, IReadOnlyDictionary<string, string> tenantCodes, TimeZoneInfo zone)
    {
        _all = all;
        _word = word;
        _zone = zone;
        _codes = new Dictionary<string, string>(tenantCodes) { [all.Owner.Id] = word("Person", "Owner") };
        int last = tenantCodes.Values.Select(code => int.TryParse(code.TrimStart('K'), CultureInfo.InvariantCulture, out int number) ? number : 0).DefaultIfEmpty().Max();
        foreach (Person tenant in Tenants.Where(tenant => !_codes.ContainsKey(tenant.Id)))
        {
            _codes[tenant.Id] = $"K{++last}";
        }
    }

    private IEnumerable<Person> Tenants => _all.Tenants.Select(line => line.Tenant);

    private IEnumerable<Person> People => Tenants.Prepend(_all.Owner);

    private IEnumerable<(string Room, Invoice Invoice)> Invoices =>
        _all.Rooms.SelectMany(room => room.Invoices.Select(invoice => (room.Code, invoice)))
            .OrderByDescending(pair => (pair.invoice.Year, pair.invoice.Month)).ThenByDescending(pair => pair.invoice.Number, StringComparer.Ordinal)
            .ThenBy(pair => pair.Code, StringComparer.Ordinal);

    /// <summary>The owner's own details.</summary>
    /// <returns>The details by name.</returns>
    public Dictionary<string, object?> Owner() => Details(_all.Owner, lease => lease.Owner);

    /// <summary>The rows of one sheet.</summary>
    /// <param name="sheet">The sheet's name, one of <see cref="SheetKeys"/>.</param>
    /// <returns>The rows, in the order they are shown.</returns>
    public IReadOnlyList<SheetRow> Of(string sheet) => (sheet switch
    {
        "areas" => Areas(),
        "charge_types" => ChargeTypes(),
        "rooms" => Rooms(),
        "prices" => Prices(),
        "meters" => Meters(),
        "readings" => Readings(),
        SheetKeys.Tenants => TenantRows(),
        "leases" => Leases(),
        "residents" => Residents(),
        "cards" => Cards(),
        "registrations" => Registrations(),
        "invoices" => InvoiceRows(),
        "charges" => Charges(),
        "payments" => Payments(),
        "files" => Files(),
        "history" => History(),
        _ => throw new ArgumentException($"The workbook has no sheet \"{sheet}\".", nameof(sheet)),
    }).Select(cells => new SheetRow(cells)).ToList();

    private static string NameOf(Person person) => $"{person.LastName} {person.FirstName}";

    private static string? Masked(string? number) =>
        number is null ? null : new string('*', Math.Max(number.Length - VisibleDigits, VisibleDigits)) + (number.Length > VisibleDigits ? number[^VisibleDigits..] : string.Empty);

    private static decimal Number(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Joined(string separator, IEnumerable<string> texts) => string.Join(separator, texts) is { Length: > 0 } text ? text : null;

    // "1000 → 1100", and what a meter behind it used: "1000 → 1100 - (20 → 50)"
    private static string? Segments(Charge charge)
    {
        string own = string.Join(" + ", charge.MeterSegments.Where(segment => !segment.Deducted).Select(Between));
        return Joined(string.Empty, [own, .. charge.MeterSegments.Where(segment => segment.Deducted).Select(segment => $" - ({Between(segment)})")]);

        static string Between(MeterSegment segment) => $"{segment.From.Value} → {segment.To.Value}";
    }

    private static Dictionary<string, object?> Details(Person person, Func<Lease, LeaseParty> partyOf)
    {
        IdentityCard? card = person.Documents.LastOrDefault(document => document.IdentityCard is not null)?.IdentityCard;
        // a lease can also be a paper of someone who signed with the tenant it names
        LeaseParty? party = person.Documents.Where(document => document.Lease is not null).OrderBy(document => document.Lease.SignedOn, StringComparer.Ordinal)
            .Select(document => partyOf(document.Lease)).LastOrDefault(party => (party.LastName, party.FirstName) == (person.LastName, person.FirstName));
        List<ContactDetail> contacts = person.Documents.Select(document => document.ContactDetail).OfType<ContactDetail>().ToList();
        ContactDetail? phone = First(ContactKind.Phone), zalo = First(ContactKind.Zalo), email = First(ContactKind.Email);
        string? birthDate = card?.BirthDate ?? (party is { HasBirthDate: true } ? party.BirthDate : null);
        return new Dictionary<string, object?>
        {
            ["last_name"] = person.LastName,
            ["first_name"] = person.FirstName,
            ["phone"] = phone?.Value,
            ["zalo"] = zalo?.Value,
            ["email"] = email?.Value,
            ["other_contact"] = Joined("; ", contacts.Where(contact => contact != phone && contact != zalo && contact != email).Select(contact => contact.Value)),
            ["birth_date"] = birthDate is null ? null : Day(birthDate),
            ["identity_number"] = Masked(card?.Number ?? party?.IdentityNumber),
            ["address"] = card?.PlaceOfResidence ?? party?.Address,
        };

        ContactDetail? First(ContactKind kind) => contacts.Find(contact => contact.Kind == kind);
    }

    private string Word<T>(T value)
        where T : struct, Enum => _word(typeof(T).Name, value.ToString());

    private IEnumerable<Dictionary<string, object?>> Areas() =>
        from area in _all.Areas
        orderby area.HasRemovedOn, area.Code
        select new Dictionary<string, object?>
        {
            ["code"] = area.Code,
            ["name"] = area.Name,
            ["address"] = area.Address,
            ["collection_day"] = area.CollectionDay,
            ["due_days"] = area.DueDays,
            ["removed_on"] = area.HasRemovedOn ? Day(area.RemovedOn) : null,
        };

    private IEnumerable<Dictionary<string, object?>> ChargeTypes() =>
        from area in _all.Areas
        orderby area.HasRemovedOn, area.Code
        from type in area.ChargeTypes
        select new Dictionary<string, object?>
        {
            ["area"] = area.Code,
            ["code"] = type.Code,
            ["name"] = type.Name,
            ["method"] = Word(type.Method),
            ["unit_price"] = type.HasUnitPrice ? Number(type.UnitPrice) : null,
            ["unit"] = type.HasUnit ? type.Unit : null,
            ["room_kinds"] = Joined(", ", type.RoomKinds.Select(Word)),
        };

    private IEnumerable<Dictionary<string, object?>> Rooms() =>
        from room in _all.Rooms
        orderby room.HasRemovedOn, room.Code
        let codes = room.Code.Split('_')
        select new Dictionary<string, object?>
        {
            ["area"] = codes[0],
            ["code"] = codes[1],
            ["name"] = room.Name,
            ["kind"] = Word(room.Kind),
            ["removed_on"] = room.HasRemovedOn ? Day(room.RemovedOn) : null,
        };

    private IEnumerable<Dictionary<string, object?>> Prices() =>
        from room in _all.Rooms
        from price in room.Prices.OrderBy(price => price.Key, StringComparer.Ordinal)
        select new Dictionary<string, object?> { ["room"] = room.Code, ["charge_type"] = price.Key, ["price"] = Number(price.Value) };

    private IEnumerable<Dictionary<string, object?>> Meters() =>
        from room in _all.Rooms
        from meter in room.Meters
        orderby room.Code, meter.ChargeType, meter.InstalledOn
        select new Dictionary<string, object?>
        {
            ["room"] = room.Code,
            ["charge_type"] = meter.ChargeType,
            ["installed_on"] = Day(meter.InstalledOn),
            ["start_value"] = meter.Readings.FirstOrDefault()?.Value,
            ["retired_on"] = meter.HasRetiredOn ? Day(meter.RetiredOn) : null,
            ["behind"] = meter.HasBehind ? meter.Behind : null,
        };

    // the first reading of a meter is the one it starts with, on the sheet of meters
    private IEnumerable<Dictionary<string, object?>> Readings() =>
        from room in _all.Rooms
        from meter in room.Meters
        from reading in meter.Readings.Skip(1)
        orderby reading.ReadOn, room.Code, meter.ChargeType
        select new Dictionary<string, object?>
        {
            ["room"] = room.Code,
            ["charge_type"] = meter.ChargeType,
            ["read_on"] = Day(reading.ReadOn),
            ["value"] = reading.Value,
        };

    private IEnumerable<Dictionary<string, object?>> TenantRows() =>
        Tenants.Select(tenant => new Dictionary<string, object?>(Details(tenant, lease => lease.Tenant)) { ["code"] = _codes[tenant.Id], ["id"] = tenant.Id });

    private IEnumerable<Dictionary<string, object?>> Leases() =>
        from document in People.SelectMany(person => person.Documents).Where(document => document.Lease is not null).DistinctBy(document => document.Id)
        let lease = document.Lease
        orderby lease.StartOn, lease.Number
        let signers = Tenants.Where(tenant => tenant.Documents.Any(paper => paper.Id == document.Id))
            .OrderByDescending(tenant => (tenant.LastName, tenant.FirstName) == (lease.Tenant.LastName, lease.Tenant.FirstName)).Select(tenant => _codes[tenant.Id]).ToList()
        select new Dictionary<string, object?>
        {
            ["number"] = lease.Number,
            ["room"] = _all.LeaseRooms.TryGetValue(document.Id, out string? room) ? room : null,
            ["tenant"] = signers.FirstOrDefault(),
            ["others"] = Joined(", ", signers.Skip(1)),
            ["signed_on"] = Day(lease.SignedOn),
            ["start_on"] = Day(lease.StartOn),
            ["contract_end_on"] = Day(lease.ContractEndOn),
            ["monthly_rent"] = Number(lease.MonthlyRent),
            ["deposit"] = Number(lease.Deposit),
            ["payment_day"] = lease.HasPaymentDay ? lease.PaymentDay : null,
            ["max_occupants"] = lease.HasMaxOccupants ? lease.MaxOccupants : null,
            ["terms"] = lease.HasTerms ? lease.Terms : null,
            ["ended_on"] = lease.HasEndedOn ? Day(lease.EndedOn) : null,
            ["end_reason"] = lease.HasEndReason ? lease.EndReason : null,
            ["id"] = document.Id,
        };

    private IEnumerable<Dictionary<string, object?>> Residents() =>
        from line in _all.Tenants
        where line.HasRoom
        orderby line.Room
        select new Dictionary<string, object?> { ["room"] = line.Room, ["tenant"] = _codes[line.Tenant.Id] };

    private IEnumerable<Dictionary<string, object?>> Cards() =>
        from person in People
        from document in person.Documents
        where document.IdentityCard is not null
        let card = document.IdentityCard
        select new Dictionary<string, object?>
        {
            ["tenant"] = _codes[person.Id],
            ["number"] = Masked(card.Number),
            ["last_name"] = card.LastName,
            ["first_name"] = card.FirstName,
            ["birth_date"] = Day(card.BirthDate),
            ["sex"] = card.Sex,
            ["nationality"] = card.Nationality,
            ["place_of_origin"] = card.PlaceOfOrigin,
            ["place_of_residence"] = card.PlaceOfResidence,
            ["issued_on"] = Day(card.IssuedOn),
            ["expires_on"] = card.HasExpiresOn ? Day(card.ExpiresOn) : null,
            ["id"] = document.Id,
        };

    private IEnumerable<Dictionary<string, object?>> Registrations() =>
        from person in People
        from document in person.Documents
        where document.ResidenceRegistration is not null
        let paper = document.ResidenceRegistration
        select new Dictionary<string, object?>
        {
            ["tenant"] = _codes[person.Id],
            ["identity_number"] = Masked(paper.IdentityNumber),
            ["last_name"] = paper.LastName,
            ["first_name"] = paper.FirstName,
            ["birth_date"] = Day(paper.BirthDate),
            ["address"] = paper.Address,
            ["start_on"] = Day(paper.StartOn),
            ["expires_on"] = Day(paper.ExpiresOn),
            ["registered_by"] = paper.RegisteredBy,
            ["confirmed_on"] = Day(paper.ConfirmedOn),
            ["id"] = document.Id,
        };

    private IEnumerable<Dictionary<string, object?>> InvoiceRows() =>
        from pair in Invoices
        let invoice = pair.Invoice
        select new Dictionary<string, object?>
        {
            ["number"] = invoice.HasNumber ? invoice.Number : null,
            ["room"] = pair.Room,
            ["year"] = invoice.Year,
            ["month"] = invoice.Month,
            ["status"] = Word(invoice.Status),
            ["issued_on"] = invoice.HasIssuedOn ? Day(invoice.IssuedOn) : null,
            ["due_on"] = invoice.HasDueOn ? Day(invoice.DueOn) : null,
            ["total"] = Number(invoice.Total),
            ["paid"] = Number(invoice.Paid),
            ["balance"] = Number(invoice.Balance),
            ["moved_in_on"] = invoice.HasMovedInOn ? Day(invoice.MovedInOn) : null,
            ["note"] = invoice.HasNote ? invoice.Note : null,
            ["void_reason"] = invoice.HasVoidReason ? invoice.VoidReason : null,
        };

    // the tab first, then the lines of each invoice, then what was cancelled
    private IEnumerable<Dictionary<string, object?>> Charges() =>
        from line in _all.Rooms.SelectMany(room => room.Tab.Select(charge => (room.Code, Invoice: (Invoice?)null, Charge: charge)))
            .Concat(Invoices.SelectMany(pair => pair.Invoice.Items.Select(charge => (Code: pair.Room, Invoice: (Invoice?)pair.Invoice, Charge: charge))))
            .Concat(_all.Rooms.SelectMany(room => room.Cancelled.Select(charge => (room.Code, Invoice: (Invoice?)null, Charge: charge))))
        let charge = line.Charge
        select new Dictionary<string, object?>
        {
            ["invoice"] = line.Invoice is { HasNumber: true } ? line.Invoice.Number : null,
            ["room"] = line.Code,
            ["year"] = line.Invoice?.Year,
            ["month"] = line.Invoice?.Month,
            ["name"] = charge.Name,
            ["status"] = Word(charge.Status),
            ["start_on"] = charge.HasStartOn ? Day(charge.StartOn) : null,
            ["end_on"] = charge.HasEndOn ? Day(charge.EndOn) : null,
            ["added_on"] = charge.HasAddedOn ? Day(charge.AddedOn) : null,
            ["meter"] = Segments(charge),
            ["quantity"] = charge.HasQuantity ? Number(charge.Quantity) : null,
            ["unit"] = charge.HasUnit ? charge.Unit : null,
            ["unit_price"] = charge.HasUnitPrice ? Number(charge.UnitPrice) : null,
            ["amount"] = Number(charge.Amount),
            ["note"] = charge.HasNote ? charge.Note : null,
            ["cancel_reason"] = charge.HasCancelReason ? charge.CancelReason : null,
        };

    private IEnumerable<Dictionary<string, object?>> Payments() =>
        from pair in Invoices
        from payment in pair.Invoice.Payments
        orderby payment.PaidOn descending
        select new Dictionary<string, object?>
        {
            ["invoice"] = pair.Invoice.Number,
            ["room"] = pair.Room,
            ["paid_on"] = Day(payment.PaidOn),
            ["amount"] = Number(payment.Amount),
        };

    private IEnumerable<Dictionary<string, object?>> Files() =>
        from paper in People.SelectMany(person => person.Documents.Select(document => (Person: person, Document: document))).GroupBy(pair => pair.Document.Id)
        from file in paper.First().Document.Files
        from location in file.Locations
        orderby location.SavedAt.ToDateTime() descending
        select new Dictionary<string, object?>
        {
            ["document"] = KindOf(paper.First().Document),
            ["holder"] = string.Join(", ", paper.Select(pair => NameOf(pair.Person))),
            ["content_type"] = file.ContentType,
            ["size"] = Math.Ceiling(file.Size / 1024m),
            ["location"] = Word(location.Kind),
            ["path"] = location.Path,
            ["saved_at"] = LocalTime(location.SavedAt),
            ["sha256"] = file.Sha256,
        };

    // a person, a paper, a file or a charge is named by its id there; one that is gone stays blank, as an id says nothing to the owner
    private IEnumerable<Dictionary<string, object?>> History()
    {
        Dictionary<string, string> names = new Dictionary<string, string>();
        foreach (Person person in People)
        {
            names[person.Id] = NameOf(person);
            foreach (Document document in person.Documents)
            {
                string paper = $"{KindOf(document)}, {NameOf(person)}";
                names.TryAdd(document.Id, paper);
                foreach (DocumentFile file in document.Files)
                {
                    names.TryAdd(file.Id, paper);
                }
            }
        }

        foreach (Room room in _all.Rooms)
        {
            foreach (Charge charge in room.Tab.Concat(room.Cancelled).Concat(room.Invoices.SelectMany(invoice => invoice.Items)))
            {
                names[charge.Id] = $"{charge.Name}, {room.Code}";
            }
        }

        return _all.History.Reverse().Select(line => new Dictionary<string, object?>
        {
            ["at"] = LocalTime(line.At),
            ["command"] = _word("Command", line.Command),
            ["target"] = names.GetValueOrDefault(line.Target) ?? (Guid.TryParse(line.Target, out _) ? null : line.Target),
        });
    }

    private string KindOf(Document document) => _word("Document", document.KindCase.ToString());

    private DateTime LocalTime(Google.Protobuf.WellKnownTypes.Timestamp moment) => TimeZoneInfo.ConvertTimeFromUtc(moment.ToDateTime(), _zone);
}
