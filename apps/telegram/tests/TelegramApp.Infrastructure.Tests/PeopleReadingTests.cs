using System.Globalization;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Tests;

// tenants, residents, papers, readings and a lease's end read back (APP-004, part 4a); fake people and numbers only
public sealed class PeopleReadingTests : IDisposable
{
    private static readonly string OwnerId = Guid.CreateVersion7().ToString();
    private static readonly string FirstId = Guid.CreateVersion7().ToString();
    private static readonly string SecondId = Guid.CreateVersion7().ToString();
    private static readonly string LeaseId = Guid.CreateVersion7().ToString();
    private static readonly string CardId = Guid.CreateVersion7().ToString();
    private static readonly string SecondLeaseId = Guid.CreateVersion7().ToString();

    private readonly FakeWorkbook _file = new FakeWorkbook();
    private readonly FakeHousingService _housing = new FakeHousingService(Saved());
    private readonly HousingWorkbook _workbook;

    public PeopleReadingTests() => _workbook = new HousingWorkbook(
        _housing, new FakeOwner { Id = Guid.Parse(OwnerId) }, _file.Folder, TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(7), "test", "test"),
        new FakeTime());

    public void Dispose() => _file.Dispose();

    private Task<WorkbookCheck> CheckAsync() => _workbook.CheckAsync(CancellationToken.None);

    private Task<WorkbookSaved> SaveAsync(WorkbookCheck check) => _workbook.SaveAsync(check, CancellationToken.None);

    private static MeterReading Reading(string readOn, int value) => new MeterReading { ReadOn = readOn, Value = value };

    private static Document Registration(string lastName, string startOn) => new Document
    {
        Id = Guid.CreateVersion7().ToString(),
        ResidenceRegistration = new ResidenceRegistration
        {
            LastName = lastName,
            FirstName = "X",
            IdentityNumber = "001234567890",
            BirthDate = "1990-01-02",
            Address = "AT1",
            StartOn = startOn,
            ExpiresOn = "2027-12-31",
            RegisteredBy = "Owner A",
            ConfirmedOn = startOn,
        },
    };

    // one area; room P1 let by lease L-001 to K1, who lives there with a card and a phone; P2 by L-002 to K2; P1's meter read three times
    private static Everything Saved()
    {
        Person first = new Person
        {
            Id = FirstId,
            LastName = "Tran",
            FirstName = "B",
            Documents =
            {
                new Document { Id = Guid.CreateVersion7().ToString(), ContactDetail = new ContactDetail { Kind = ContactKind.Phone, Value = "0911" } },
                Registration("Tran", "2026-11-06"),
                new Document
                {
                    Id = LeaseId,
                    Lease = new Lease
                    {
                        Number = "L-001", SignedOn = "2026-11-01", StartOn = "2026-11-05", ContractEndOn = "2027-11-04", MonthlyRent = "3000000", Deposit = "3000000",
                        Owner = new LeaseParty { LastName = "Owner", FirstName = "A", IdentityNumber = "001122334455", Phone = "0900", Address = "1 River Road" },
                        Tenant = new LeaseParty { LastName = "Tran", FirstName = "B", IdentityNumber = "009988776655", Phone = "0911", Address = "2 Hill Road" },
                    },
                },
                new Document
                {
                    Id = CardId,
                    IdentityCard = new IdentityCard
                    {
                        Number = "009988776655", LastName = "Tran", FirstName = "B", BirthDate = "1990-01-02", Sex = "F", Nationality = "VN",
                        PlaceOfOrigin = "Town", PlaceOfResidence = "2 Hill Road", IssuedOn = "2021-03-04",
                    },
                },
            },
        };
        Room main = new Room
        {
            Code = "AT1_P1",
            Name = "Room P1",
            Kind = RoomKind.Room,
            Owed = "0",
            Meters = { new Meter { ChargeType = "ELEC", InstalledOn = "2026-11-05", Readings = { Reading("2026-11-05", 1_000), Reading("2026-12-05", 1_100), Reading("2026-12-20", 1_180) } } },
        };
        return new Everything
        {
            Owner = new Person { Id = OwnerId, LastName = "Owner", FirstName = "A" },
            Areas =
            {
                new Area
                {
                    Code = "AT1", Name = "Riverside", Address = "1 River Road", CollectionDay = 5, DueDays = 7,
                    ChargeTypes = { new ChargeType { Code = "ELEC", Name = "Electricity", Method = ChargeMethod.Metered, UnitPrice = "3500", Unit = "kWh" } },
                },
            },
            Rooms = { main, new Room { Code = "AT1_P2", Name = "Room P2", Kind = RoomKind.Room, Owed = "0" } },
            Tenants =
            {
                new TenantLine { Tenant = first, Room = "AT1_P1" },
                new TenantLine
                {
                    Tenant = new Person
                    {
                        Id = SecondId, LastName = "Le", FirstName = "C",
                        Documents =
                        {
                            Registration("Le", "2026-12-02"),
                            new Document
                            {
                                Id = SecondLeaseId,
                                Lease = new Lease
                                {
                                    Number = "L-002", SignedOn = "2026-12-01", StartOn = "2026-12-01", ContractEndOn = "2027-11-30", MonthlyRent = "2500000",
                                    Deposit = "2500000", Owner = new LeaseParty { LastName = "Owner", FirstName = "A", IdentityNumber = "001122334455", Phone = "0900", Address = "1 River Road" },
                                    Tenant = new LeaseParty { LastName = "Le", FirstName = "C", IdentityNumber = "007766554433", Phone = "0922", Address = "4 Hill Road" },
                                },
                            },
                        },
                    },
                    Room = "AT1_P2",
                },
            },
            LeaseRooms = { [LeaseId] = "AT1_P1", [SecondLeaseId] = "AT1_P2" },
        };
    }

    private static List<string> Said(WorkbookCheck check) =>
        (check.Answer == WorkbookAnswer.Problems ? check.Problems : check.Changes.Select(change => change.Line)).Select(phrase =>
        {
            string text = phrase.English;
            for (int index = 0; index < phrase.Values.Count; index++)
            {
                string value = phrase.Values[index] is DateOnly day ? day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Convert.ToString(phrase.Values[index], CultureInfo.InvariantCulture)!;
                text = text.Replace($"{{{index}}}", value, StringComparison.Ordinal);
            }

            return text;
        }).ToList();

    private async Task WrittenAsync() => Assert.Equal(WorkbookAnswer.Written, (await CheckAsync()).Answer);

    // what the service would keep once the new tenant is saved
    private void KeepNewTenant(string lastName, string firstName) => _housing.WhileAsked = () =>
    {
        if (_housing.Given.Count > 0 && !_housing.All.Tenants.Any(line => line.Tenant.Id == _housing.Given[0]))
        {
            _housing.All.Tenants.Add(new TenantLine { Tenant = new Person { Id = _housing.Given[0], LastName = lastName, FirstName = firstName } });
        }
    };

    [Fact]
    public async Task Save_ANewTenantWithPapers_SavedInOrderAndTheRowKeepsItsCode()
    {
        await WrittenAsync();
        _file.Type("tenants", 2, ("code", "K7"), ("last_name", "Pham"), ("first_name", "D"), ("zalo", "0933"));
        _file.Type("residents", 2, ("room", "AT1_P1"), ("tenant", "K7"), ("moved_in_on", new DateTime(2026, 12, 10)));
        _file.Type(
            "cards", 1, ("tenant", "K7"), ("number", "012345678901"), ("last_name", "Pham"), ("first_name", "D"), ("birth_date", new DateTime(1995, 5, 6)), ("sex", "M"),
            ("nationality", "VN"), ("place_of_origin", "Town"), ("place_of_residence", "3 Lake Road"), ("issued_on", new DateTime(2022, 7, 8)));
        _file.Type(
            "registrations", 2, ("tenant", "K7"), ("identity_number", "012345678901"), ("last_name", "Pham"), ("first_name", "D"), ("birth_date", new DateTime(1995, 5, 6)),
            ("address", "AT1_P1"), ("start_on", new DateTime(2026, 12, 10)), ("expires_on", new DateTime(2027, 12, 10)), ("registered_by", "Owner A"),
            ("confirmed_on", new DateTime(2026, 12, 11)));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(
            [
                "Tenant K7: Pham D",
                "Tenant K7, zalo: 0933",
                "Tenant K7 moves into AT1_P1",
                "Tenant K7: ID card ********8901",
                "Tenant K7: residence registration from 2026-12-10 to 2027-12-10",
            ],
            Said(check));
        KeepNewTenant("Pham", "D");

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.Written, 5), await SaveAsync(check));

        string tenant = _housing.Given[0];
        Assert.Equal(["AddTenant", "AddDocument", "MoveTenantIn", "AddDocument", "AddDocument"], _housing.Calls.Select(call => call.Name));
        Assert.All(_housing.Requests<AddDocumentRequest>("AddDocument"), request => Assert.Equal(tenant, request.PersonId));
        Assert.Equal((tenant, "AT1_P1"), (_housing.Request<MoveTenantInRequest>("MoveTenantIn").TenantId, _housing.Request<MoveTenantInRequest>("MoveTenantIn").Room));
        IdentityCard card = _housing.Requests<AddDocumentRequest>("AddDocument")[1].IdentityCard;
        Assert.Equal(("012345678901", "1995-05-06", "2022-07-08", false), (card.Number, card.BirthDate, card.IssuedOn, card.HasExpiresOn));
        Assert.Equal(["K1", "K2", "K7"], _file.Column("tenants.code"));
        Assert.Equal([FirstId, SecondId, tenant], _file.Column("tenants.id"));
    }

    [Fact]
    public async Task Check_ANewLease_WaitsWithItsResidentsAndTheWorkbookStays()
    {
        await WrittenAsync();
        _file.Type("leases", 2, ("number", "L-003"), ("room", "AT1_P2"), ("tenant", "K2"), ("monthly_rent", 2500000));
        _file.Type("residents", 2, ("room", "AT1_P2"), ("tenant", "K1"));
        _file.Type("tenants", 1, ("first_name", "Cuong"));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(["Tenant K2: new name Le Cuong"], Said(check));
        byte[] before = await File.ReadAllBytesAsync(_file.Path);

        Assert.Equal(new WorkbookSaved(WorkbookAnswer.OtherSheets, 1), await SaveAsync(check));

        Assert.Equal(["Rename"], _housing.Calls.Select(call => call.Name));
        Assert.Equal(before, await File.ReadAllBytesAsync(_file.Path));
    }

    [Fact]
    public async Task Save_ANewTenantWhoseIdDetailsWait_ItsIdIsStillWrittenSoItIsNotAddedTwice()
    {
        await WrittenAsync();
        _file.Type("tenants", 2, ("code", "K3"), ("last_name", "Pham"), ("first_name", "D"), ("identity_number", "012345678901"));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(["Tenant K3: Pham D"], Said(check));
        KeepNewTenant("Pham", "D");

        Assert.Equal(WorkbookAnswer.OtherSheets, (await SaveAsync(check)).Answer);

        Assert.Equal([FirstId, SecondId, _housing.Given[0]], _file.Column("tenants.id"));
        Assert.Equal("012345678901", _file.Column("tenants.identity_number")[2]);
        WorkbookCheck again = await CheckAsync();
        Assert.Equal((WorkbookAnswer.OtherSheets, 0), (again.Answer, again.Changes.Count));
    }

    [Fact]
    public async Task Check_PeopleEdited_TheirCallsWithTheRemovalsLast()
    {
        await WrittenAsync();
        _file.Type("tenants", 0, ("last_name", "Tran Thi"), ("phone", "0912"));
        _file.DeleteRow("tenants", 1);
        _file.Type("residents", 0, ("room", "AT1_P2"));
        _file.DeleteRow("residents", 1);
        _file.Type("leases", 0, ("ended_on", new DateTime(2026, 12, 31)), ("end_reason", "moved away"));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(
            [
                "Tenant K1: new name Tran Thi B",
                "Tenant K1, phone: 0912",
                "Tenant K1 moves from AT1_P1 to AT1_P2",
                "Tenant K2 moves out of AT1_P2",
                "Lease L-001: ended on 2026-12-31, moved away",
                "Tenant K2 (Le C)",
            ],
            Said(check));
        Assert.Equal([false, false, false, true, true, true], check.Changes.Select(change => change.IsRemoval));
        await SaveAsync(check);
        Assert.Equal(
            ["Rename", "ChangeContact", "MoveTenantOut", "MoveTenantIn", "MoveTenantOut", "EndLease", "RemoveTenant"], _housing.Calls.Select(call => call.Name));
        Assert.Equal([FirstId, SecondId], _housing.Requests<MoveTenantOutRequest>("MoveTenantOut").Select(request => request.TenantId));
        EndLeaseRequest end = _housing.Request<EndLeaseRequest>("EndLease");
        Assert.Equal((LeaseId, "2026-12-31", "moved away"), (end.LeaseId, end.EndedOn, end.Reason));
        Assert.Equal(SecondId, _housing.Request<RemoveTenantRequest>("RemoveTenant").TenantId);
    }

    [Fact]
    public async Task Check_AResidentRowTakenAway_MovesOut()
    {
        await WrittenAsync();
        _file.DeleteRow("residents", 0);

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(["Tenant K1 moves out of AT1_P1"], Said(check));
        await SaveAsync(check);
        Assert.Equal(FirstId, _housing.Request<MoveTenantOutRequest>("MoveTenantOut").TenantId);
    }

    [Fact]
    public async Task Check_ACardTypedAgain_TheNewAddedTheOldRemoved()
    {
        await WrittenAsync();
        _file.DeleteRow("cards", 0);
        _file.Type(
            "cards", 0, ("tenant", "K1"), ("number", "009988776655"), ("last_name", "Tran"), ("first_name", "B"), ("birth_date", new DateTime(1990, 1, 2)), ("sex", "F"),
            ("nationality", "VN"), ("place_of_origin", "Town"), ("place_of_residence", "5 Hill Road"), ("issued_on", new DateTime(2026, 12, 1)),
            ("expires_on", new DateTime(2041, 1, 2)));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(["Tenant K1: ID card ********6655", "Tenant K1, ID card ********6655"], Said(check));
        await SaveAsync(check);
        Assert.Equal(["AddDocument", "RemoveDocument"], _housing.Calls.Select(call => call.Name));
        Assert.Equal(("5 Hill Road", "2041-01-02"), (_housing.Request<AddDocumentRequest>("AddDocument").IdentityCard.PlaceOfResidence, _housing.Request<AddDocumentRequest>("AddDocument").IdentityCard.ExpiresOn));
        Assert.Equal(CardId, _housing.Request<RemoveDocumentRequest>("RemoveDocument").DocumentId);
    }

    [Fact]
    public async Task Check_Readings_ANewOneAndTheLastCorrected()
    {
        await WrittenAsync();
        _file.Type("readings", 1, ("value", 1190));
        _file.Type("readings", 2, ("room", "AT1_P1"), ("charge_type", "ELEC"), ("read_on", new DateTime(2026, 12, 28)), ("value", 1250));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(["Room AT1_P1, ELEC: the reading on 2026-12-20 is now 1190", "Room AT1_P1, ELEC: reading 1250 on 2026-12-28"], Said(check));
        await SaveAsync(check);
        Assert.Equal(["RemoveLastReading", "RecordReading", "RecordReading"], _housing.Calls.Select(call => call.Name));
        Assert.Equal([("2026-12-20", 1_190), ("2026-12-28", 1_250)], _housing.Requests<RecordReadingRequest>("RecordReading").Select(request => (request.ReadOn, request.Value)));
    }

    [Fact]
    public async Task Check_TheLastTwoReadingsTakenAway_TheNewestFirst()
    {
        await WrittenAsync();
        _file.DeleteRow("readings", 1);
        _file.DeleteRow("readings", 0);
        _file.Type("readings", 0, ("room", "AT1_P1"), ("charge_type", "ELEC"), ("read_on", new DateTime(2026, 12, 6)), ("value", 1105));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(
            ["Room AT1_P1, ELEC, reading 1180 on 2026-12-20", "Room AT1_P1, ELEC, reading 1100 on 2026-12-05", "Room AT1_P1, ELEC: reading 1105 on 2026-12-06"],
            Said(check));
        Assert.Equal([true, true, false], check.Changes.Select(change => change.IsRemoval));
        await SaveAsync(check);
        Assert.Equal(["RemoveLastReading", "RemoveLastReading", "RecordReading"], _housing.Calls.Select(call => call.Name));
    }

    [Fact]
    public async Task Check_WhatCannotBeSaved_AreProblems()
    {
        await WrittenAsync();
        _file.DeleteRow("readings", 0);
        _file.Type("tenants", 0, ("address", "9 New Road"));
        _file.Type("tenants", 2, ("code", "K1"), ("last_name", "Vo"), ("first_name", "E"));
        _file.Type("leases", 0, ("monthly_rent", 3200000));
        _file.Type("cards", 0, ("sex", "M"));
        _file.Type("registrations", 0, ("address", "AT1_P1"));
        _file.Type(
            "cards", 1, ("tenant", "K9"), ("number", "****5678"), ("last_name", "Vo"), ("first_name", "E"), ("birth_date", new DateTime(1995, 5, 6)), ("sex", "M"),
            ("nationality", "VN"), ("place_of_origin", "Town"), ("place_of_residence", "3 Lake Road"), ("issued_on", "last year"));

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(
            [
                "readings: room AT1_P1, ELEC, the reading on 2026-12-05: only a meter's last readings can be removed or changed.",
                "tenants, row 7: the same as row 5.",
                "tenants, row 5, \"address\": this cannot be changed from the workbook yet.",
                "leases, row 5, \"monthly_rent\": this cannot be changed from the workbook yet.",
                "cards, row 5, \"sex\": this cannot be changed from the workbook yet.",
                "cards, row 6, \"number\": I do not understand \"****5678\".",
                "cards, row 6, \"issued_on\": I do not understand \"last year\".",
                "cards, row 6, \"tenant\": no tenant has the code \"K9\".",
                "registrations, row 5, \"address\": this cannot be changed from the workbook yet.",
            ],
            Said(check));
    }

    [Fact]
    public async Task Check_AContactEmptiedAndARegistrationTakenAway_AreRemovals()
    {
        await WrittenAsync();
        _file.Type("tenants", 0, ("phone", null));
        _file.DeleteRow("registrations", 1);

        WorkbookCheck check = await CheckAsync();

        Assert.Equal(["Tenant K2, residence registration from 2026-12-02 to 2027-12-31", "Tenant K1, phone 0911"], Said(check));
        Assert.All(check.Changes, change => Assert.True(change.IsRemoval));
        await SaveAsync(check);
        Assert.Equal(["RemoveDocument", "RemoveDocument"], _housing.Calls.Select(call => call.Name));
    }

    [Fact]
    public async Task Save_TheOwnersCardWhileALeaseWaits_UnderTheOwnersWordAndItsRowGetsTheId()
    {
        await WrittenAsync();
        _file.Type(
            "cards", 1, ("tenant", "ME"), ("number", "001122334455"), ("last_name", "Owner"), ("first_name", "A"), ("birth_date", new DateTime(1980, 1, 2)), ("sex", "M"),
            ("nationality", "VN"), ("place_of_origin", "Town"), ("place_of_residence", "1 River Road"), ("issued_on", new DateTime(2021, 3, 4)));
        _file.Type("leases", 2, ("number", "L-003"), ("room", "AT1_P2"));
        WorkbookCheck check = await CheckAsync();
        Assert.Equal(["Tenant ME: ID card ********4455"], Said(check));

        Assert.Equal(WorkbookAnswer.OtherSheets, (await SaveAsync(check)).Answer);

        Assert.Equal(OwnerId, _housing.Request<AddDocumentRequest>("AddDocument").PersonId);
        Assert.Equal([CardId, _housing.Given[0]], _file.Column("cards.id").Take(2));
        Assert.Equal("L-003", _file.Column("leases.number")[2]);
    }

    [Fact]
    public async Task Check_ALeaseTakenAway_IsAProblem()
    {
        await WrittenAsync();
        _file.DeleteRow("leases", 0);

        Assert.Equal(["leases: lease L-001 cannot be removed; type the day it ended instead."], Said(await CheckAsync()));
    }
}
