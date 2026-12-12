using System.Globalization;
using Housing.Api.Contracts;
using TelegramApp.Application;
using Cells = System.Collections.Generic.IReadOnlyDictionary<string, string>;

namespace TelegramApp.Infrastructure.Workbook;

// a lease's end and new leases (APP-004, parts 4a and 4b)
internal sealed partial class WorkbookChanges
{
    // the residents a new lease moves in itself, by room and code
    private readonly HashSet<string> _takenIn = [];

    // the owner's typed ID details wait for a new lease
    private bool _ownerDetailsWait;

    private void ReadLeases()
    {
        Sheet sheet = new Sheet(this, "leases", typed => typed["id"], saved => saved["id"], null, saved => saved["ended_on"].Length > 0, "ended_on");
        foreach (Pair pair in sheet.Pairs)
        {
            Cells typed = pair.Typed;
            if (pair.Saved is not { } saved)
            {
                if (typed["ended_on"].Length > 0 || typed["end_reason"].Length > 0)
                {
                    _problems.Add(new Phrase(FixedWords.ProblemNewLeaseEnded, _file.Tab("leases"), pair.Row));
                    continue;
                }

                ReadNewLease(sheet, pair);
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

    private void ReadNewLease(Sheet sheet, Pair pair)
    {
        Cells typed = pair.Typed;
        string number = typed["number"], room = typed["room"], tenant = typed["tenant"];
        List<string> codes = [tenant, .. typed["others"].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        bool ok = sheet.Filled(pair, "number", "room", "tenant", "signed_on", "start_on", "contract_end_on", "monthly_rent", "deposit")
            & sheet.TryDay(pair, "signed_on", out DateOnly? signedOn) & sheet.TryDay(pair, "start_on", out DateOnly? startOn)
            & sheet.TryDay(pair, "contract_end_on", out DateOnly? endOn) & sheet.TryAmount(pair, "monthly_rent", out decimal? rent)
            & sheet.TryAmount(pair, "deposit", out decimal? deposit) & sheet.TryWhole(pair, "payment_day", out int paymentDay)
            & sheet.TryWhole(pair, "max_occupants", out int maxOccupants);
        List<Func<string>> ids = [];
        foreach (string code in codes.Where(code => code.Length > 0).Distinct())
        {
            // the owner signs on the other side
            if (code != _file.Word("Person", "Owner") && PersonId(code) is { } id)
            {
                ids.Add(id);
                continue;
            }

            string column = code == tenant ? "tenant" : "others";
            _problems.Add(new Phrase(FixedWords.ProblemNoTenant, _file.Tab("leases"), pair.Row, _file.Heading("leases", column), code));
            ok = false;
        }

        _ownerDetailsWait = false;
        _detailsWait.Remove(tenant);
        LeaseParty? owner = OwnerParty(number);
        LeaseParty? party = tenant.Length > 0 && ok ? TenantParty(number, tenant) : null;
        if (!ok || owner is null || party is null)
        {
            return;
        }

        NewLease lease = new NewLease
        {
            Number = number,
            SignedOn = Text(signedOn!.Value),
            Owner = owner,
            Tenant = party,
            StartOn = Text(startOn!.Value),
            ContractEndOn = Text(endOn!.Value),
            MonthlyRent = Text(rent!.Value),
            Deposit = Text(deposit!.Value),
        };
        if (typed["payment_day"].Length > 0)
        {
            lease.PaymentDay = paymentDay;
        }

        if (typed["max_occupants"].Length > 0)
        {
            lease.MaxOccupants = maxOccupants;
        }

        if (typed["terms"].Length > 0)
        {
            lease.Terms = typed["terms"];
        }

        int row = pair.Row;
        string signers = string.Join(", ", codes.Distinct());
        // until the owner turns the move-in rule on, their leases are already lived in: recorded as they are, with nothing billed
        if (!_moveIns)
        {
            Change(FixedWords.SignLease, [number, signers, room], async cancellationToken =>
            {
                SignLeaseRequest request = new SignLeaseRequest { Room = room, Lease = lease };
                request.TenantIds.AddRange(ids.Select(id => id()));
                Document paper = await _rooms.SignLeaseAsync(request, Owner, cancellationToken: cancellationToken);
                _given.Add(("leases", row, paper.Id));
            });
            return;
        }

        if (StartReadings(pair, room, signedOn.Value) is not { } start)
        {
            return;
        }

        foreach (string code in codes)
        {
            _takenIn.Add(Key(room, code));
        }

        string meters = start.Count == 0 ? "-" : string.Join(", ", start.Select(reading => $"{reading.Type} {reading.Value}"));
        Change(FixedWords.TakeIn, [number, signers, room, signedOn.Value, deposit!.Value, meters], async cancellationToken =>
        {
            TakeInTenantRequest request = new TakeInTenantRequest { Room = room, MovedInOn = Text(signedOn.Value), Lease = lease };
            request.TenantIds.AddRange(ids.Select(id => id()));

            // a meter already read on the day needs no reading again
            request.Lines.AddRange(start.Where(reading => reading.Day < signedOn.Value).Select(reading =>
                new BillLine { ChargeType = reading.Type, Value = reading.Value.ToString(CultureInfo.InvariantCulture) }));
            TakenIn taken = await _tenancy.TakeInTenantAsync(request, Owner, cancellationToken: cancellationToken);
            _given.Add(("leases", row, taken.Lease.Id));
        });
    }

    // the latest reading of each meter of the room in use, as the sheets hold them once the list is saved; null when one is after the day
    private List<(string Type, DateOnly Day, int Value)>? StartReadings(Pair pair, string room, DateOnly signedOn)
    {
        List<(string Type, DateOnly Day, int Value)> start = [];
        foreach (Cells meter in _file.Rows("meters").Values.Where(meter => meter["room"] == room && meter["retired_on"].Length == 0))
        {
            string type = meter["charge_type"];
            if (!TryDay(meter["installed_on"], out DateOnly installedOn) || !int.TryParse(meter["start_value"], CultureInfo.InvariantCulture, out int startValue))
            {
                continue;
            }

            (DateOnly Day, int Value) latest = (installedOn, startValue);
            foreach (Cells reading in _file.Rows("readings").Values.Where(reading => reading["room"] == room && reading["charge_type"] == type))
            {
                if (TryDay(reading["read_on"], out DateOnly day) && day > installedOn && int.TryParse(reading["value"], CultureInfo.InvariantCulture, out int value)
                    && (day, value).CompareTo(latest) > 0)
                {
                    latest = (day, value);
                }
            }

            start.Add((type, latest.Day, latest.Value));
        }

        List<(string Type, DateOnly Day, int Value)> after = start.Where(reading => reading.Day > signedOn).ToList();
        foreach ((string type, DateOnly day, _) in after)
        {
            _problems.Add(new Phrase(FixedWords.ProblemReadAfter, _file.Tab("leases"), pair.Row, room, type, day));
        }

        return after.Count == 0 ? start.OrderBy(reading => reading.Type, StringComparer.Ordinal).ToList() : null;
    }

    // the owner as a new lease prints them: their sheet, else the latest lease
    private LeaseParty? OwnerParty(string number)
    {
        LeaseParty? last = _all.Tenants.SelectMany(line => line.Tenant.Documents).Concat(_all.Owner.Documents).Where(document => document.Lease is not null)
            .OrderBy(document => document.Lease.SignedOn, StringComparer.Ordinal).LastOrDefault()?.Lease.Owner;
        IdentityCard? card = _all.Owner.Documents.LastOrDefault(document => document.IdentityCard is not null)?.IdentityCard;
        return Party(number, _file.Word("Person", "Owner"), SheetKeys.Owner, _file.OwnerDetails(), card, last);
    }

    // a tenant as a new lease prints them: their row, else their ID card, kept or typed in this list, else their latest lease
    private LeaseParty? TenantParty(string number, string code)
    {
        Cells typed = _file.Rows(SheetKeys.Tenants).Values.First(row => row["code"] == code);
        Person? person = _tenantIds.TryGetValue(code, out string? id) ? _all.Tenants.First(line => line.Tenant.Id == id).Tenant : null;
        IdentityCard? card = person?.Documents.LastOrDefault(document => document.IdentityCard is not null)?.IdentityCard;
        Cells? newCard = _file.Rows("cards").Values.LastOrDefault(row => row["id"].Length == 0 && row["tenant"] == code && IsNumber(row["number"]));
        if (newCard is not null)
        {
            card = new IdentityCard
            {
                Number = newCard["number"],
                PlaceOfResidence = newCard["place_of_residence"],
                BirthDate = TryDay(newCard["birth_date"], out DateOnly birthDate) ? Text(birthDate) : string.Empty,
            };
        }

        LeaseParty? last = person?.Documents.Where(document => document.Lease is not null).OrderBy(document => document.Lease.SignedOn, StringComparer.Ordinal)
            .Select(document => document.Lease.Tenant).LastOrDefault(party => (party.LastName, party.FirstName) == (person.LastName, person.FirstName));
        return Party(number, code, SheetKeys.Tenants, typed, card, last);
    }

    // one side of a new lease: what is typed, else what their card or latest lease says; null when something it needs is missing or not understood
    private LeaseParty? Party(string number, string who, string sheet, Cells typed, IdentityCard? card, LeaseParty? last)
    {
        string tab = _file.Tab(sheet);
        bool ok = true;
        string identity = typed["identity_number"];
        if (!IsNumber(identity))
        {
            // a masked number is the one already kept
            ok = identity.Length == 0 || identity.Contains('*', StringComparison.Ordinal) || NotUnderstood("identity_number", identity);
            identity = card?.Number ?? last?.IdentityNumber ?? string.Empty;
        }

        string? birthDate = card is { BirthDate.Length: > 0 } ? card.BirthDate : last is { HasBirthDate: true } ? last.BirthDate : null;
        if (typed["birth_date"].Length > 0)
        {
            ok &= TryDay(typed["birth_date"], out DateOnly day) || NotUnderstood("birth_date", typed["birth_date"]);
            birthDate = ok ? Text(day) : birthDate;
        }

        LeaseParty party = new LeaseParty
        {
            LastName = typed["last_name"],
            FirstName = typed["first_name"],
            IdentityNumber = identity,
            Phone = typed["phone"].Length > 0 ? typed["phone"] : last?.Phone ?? string.Empty,
            Address = typed["address"].Length > 0 ? typed["address"] : card?.PlaceOfResidence ?? last?.Address ?? string.Empty,
        };
        if (birthDate is not null)
        {
            party.BirthDate = birthDate;
        }

        foreach ((string column, string value) in new[]
        {
            ("last_name", party.LastName), ("first_name", party.FirstName), ("identity_number", party.IdentityNumber), ("phone", party.Phone), ("address", party.Address),
        }.Where(detail => detail.Item2.Length == 0))
        {
            _problems.Add(new Phrase(FixedWords.ProblemParty, _file.Tab("leases"), number, _file.Heading(sheet, column), who));
            ok = false;
        }

        return ok ? party : null;

        bool NotUnderstood(string column, string value)
        {
            _problems.Add(new Phrase(FixedWords.ProblemDetail, tab, who, _file.Heading(sheet, column), value));
            return false;
        }
    }

    private static bool IsNumber(string text) => text.Length > 0 && text.All(char.IsAsciiDigit);

    private static bool TryDay(string text, out DateOnly day)
    {
        bool read = DateTime.TryParseExact(text, "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime moment);
        day = DateOnly.FromDateTime(moment);
        return read;
    }
}
