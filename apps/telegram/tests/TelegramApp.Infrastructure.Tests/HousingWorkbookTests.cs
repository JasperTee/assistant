using ClosedXML.Excel;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Tests;

// fake people and numbers only
public sealed class HousingWorkbookTests : IDisposable
{
    private static readonly Guid OwnerId = Guid.CreateVersion7();
    private static readonly string TenantB = Guid.CreateVersion7().ToString();
    private static readonly string TenantC = Guid.CreateVersion7().ToString();
    private static readonly string LeaseId = Guid.CreateVersion7().ToString();

    private readonly FakeWorkbook _file = new FakeWorkbook();
    private readonly FakeQueries _housing = new FakeQueries(Everything());
    private readonly HousingWorkbook _workbook;

    public HousingWorkbookTests() => _workbook = new HousingWorkbook(_housing, _file.Folder, TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(7), "test", "test"));

    public void Dispose() => _file.Dispose();

    private Task<WorkbookState> UpdateAsync() => _workbook.UpdateAsync(OwnerId, CancellationToken.None);

    private static Room Room(string code, RoomKind kind = RoomKind.Room) => new Room { Code = code, Name = $"Room {code}", Kind = kind, Owed = "0" };

    private static Person Tenant(string id, string name, params Document[] papers) => new Person { Id = id, LastName = "Tenant", FirstName = name, Documents = { papers } };

    private static Document Contact(ContactKind kind, string value) =>
        new Document { Id = Guid.CreateVersion7().ToString(), ContactDetail = new ContactDetail { Kind = kind, Value = value } };

    private static LeaseParty Party(string last, string first, string number) =>
        new LeaseParty { LastName = last, FirstName = first, IdentityNumber = number, Phone = "0900000000", Address = "2 Test Street" };

    private static Everything Everything()
    {
        Document lease = new Document
        {
            Id = LeaseId,
            Lease = new Lease
            {
                Number = "L-001",
                SignedOn = "2026-11-01",
                StartOn = "2026-11-05",
                ContractEndOn = "2027-11-04",
                MonthlyRent = "3000000",
                Deposit = "1500000.5",
                Owner = Party("Owner", "A", "000000001234"),
                Tenant = Party("Tenant", "B", "000000005678"),
            },
            Files =
            {
                new DocumentFile
                {
                    Id = Guid.CreateVersion7().ToString(), ContentType = "image/jpeg", Size = 2_049, Sha256 = "abc",
                    Locations = { new FileLocation { Kind = LocationKind.Server, Path = "papers/1", SavedAt = Timestamp.FromDateTime(new DateTime(2026, 11, 1, 20, 0, 0, DateTimeKind.Utc)) } },
                },
            },
        };
        Room room = Room("AT1_P1", RoomKind.House);
        room.Prices.Add("NET", "90000");
        room.Meters.Add(new Meter
        {
            ChargeType = "ELEC",
            InstalledOn = "2026-11-05",
            Readings = { new MeterReading { ReadOn = "2026-11-05", Value = 1_000 }, new MeterReading { ReadOn = "2026-12-04", Value = 1_100 } },
        });
        room.Invoices.Add(new Invoice
        {
            Number = "2026-12-001",
            Year = 2026,
            Month = 12,
            Status = InvoiceStatus.Issued,
            IssuedOn = "2026-12-05",
            DueOn = "2026-12-10",
            Total = "3210000",
            Paid = "10000",
            Balance = "3200000",
            Items =
            {
                new Charge
                {
                    Id = Guid.CreateVersion7().ToString(), Name = "Electricity", Amount = "210000", Quantity = "60", Unit = "kWh", UnitPrice = "3500", Status = ChargeStatus.Issued,
                    MeterSegments =
                    {
                        new MeterSegment { From = new MeterReading { Value = 1_000 }, To = new MeterReading { Value = 1_100 } },
                        new MeterSegment { From = new MeterReading { Value = 20 }, To = new MeterReading { Value = 60 }, Deducted = true },
                    },
                },
            },
            Payments = { new Payment { Id = Guid.CreateVersion7().ToString(), Amount = "10000", PaidOn = "2026-12-06" } },
        });
        room.Tab.Add(new Charge { Id = Guid.CreateVersion7().ToString(), Name = "Repair", Amount = "-50000", AddedOn = "2026-12-07", Status = ChargeStatus.OnTab });
        Document card = new Document
        {
            Id = Guid.CreateVersion7().ToString(),
            IdentityCard = new IdentityCard
            {
                Number = "000000009999",
                LastName = "Tenant",
                FirstName = "C",
                BirthDate = "1998-03-15",
                Sex = "F",
                Nationality = "Test",
                PlaceOfOrigin = "Test Town",
                PlaceOfResidence = "3 Test Street",
                IssuedOn = "2021-06-01",
            },
        };
        return new Everything
        {
            Owner = new Person { Id = OwnerId.ToString(), LastName = "Owner", FirstName = "A", Documents = { Contact(ContactKind.Phone, "0911111111"), lease } },
            Areas =
            {
                new Area
                {
                    Code = "AT1", Name = "Riverside", Address = "1 River Road", CollectionDay = 5, DueDays = 7,
                    ChargeTypes =
                    {
                        new ChargeType { Code = "ELEC", Name = "Electricity", Method = ChargeMethod.Metered, UnitPrice = "3500.5", Unit = "kWh" },
                        new ChargeType { Code = "WATER", Name = "Water", Method = ChargeMethod.PerPerson, UnitPrice = "30000", RoomKinds = { RoomKind.Room, RoomKind.House } },
                    },
                },
            },
            Rooms = { room, Room("AT1_P2") },
            Tenants =
            {
                new TenantLine { Tenant = Tenant(TenantB, "B", Contact(ContactKind.Phone, "0922222222"), Contact(ContactKind.Phone, "0933333333"), Contact(ContactKind.Other, "at work"), lease), Room = "AT1_P1" },
                new TenantLine { Tenant = Tenant(TenantC, "C", card, lease) },
            },
            LeaseRooms = { [LeaseId] = "AT1_P1" },
            History =
            {
                new HistoryLine { At = Timestamp.FromDateTime(new DateTime(2026, 11, 1, 1, 0, 0, DateTimeKind.Utc)), Command = "AddRoom", Target = "AT1_P1" },
                new HistoryLine { At = Timestamp.FromDateTime(new DateTime(2026, 11, 1, 2, 0, 0, DateTimeKind.Utc)), Command = "SignLease", Target = LeaseId },
                new HistoryLine { At = Timestamp.FromDateTime(new DateTime(2026, 11, 1, 18, 30, 0, DateTimeKind.Utc)), Command = "RemoveTenant", Target = Guid.CreateVersion7().ToString() },
            },
        };
    }

    [Fact]
    public async Task Update_EmptyWorkbook_ShowsTheWholeDatabaseInTheOwnersWords()
    {
        Assert.Equal(WorkbookState.Written, await UpdateAsync());

        Assert.Equal(OwnerId.ToString(), _housing.AskedFor);
        Assert.Equal(["AT1", "", ""], _file.Column("areas.code"));
        Assert.Equal(["By meter", "PerPerson", ""], _file.Column("charge_types.method")); // the second has no word of the owner's
        Assert.Equal(["3500.5", "30000", ""], _file.Column("charge_types.unit_price"));
        Assert.Equal(["", "One room, Whole house", ""], _file.Column("charge_types.room_kinds"));
        Assert.Equal(["P1", "P2", ""], _file.Column("rooms.code"));
        Assert.Equal(["Whole house", "One room", ""], _file.Column("rooms.kind"));
        Assert.Equal(["90000", "", ""], _file.Column("prices.price"));
        Assert.Equal(["2026-11-05 00:00", "", ""], _file.Column("meters.installed_on"));
        Assert.Equal(["1000", "", ""], _file.Column("meters.start_value"));
        Assert.Equal(["1100", "", ""], _file.Column("readings.value"));
        Assert.Equal(["K1", "K2", ""], _file.Column("tenants.code"));
        Assert.Equal(["0922222222", "", ""], _file.Column("tenants.phone"));
        Assert.Equal(["0933333333; at work", "", ""], _file.Column("tenants.other_contact"));
        Assert.Equal(["AT1_P1", "", ""], _file.Column("residents.room"));
        Assert.Equal(["K1", "", ""], _file.Column("residents.tenant"));
        Assert.Equal(["1500000.5", "", ""], _file.Column("leases.deposit"));
    }

    [Fact]
    public async Task Update_PapersAndLeases_NameTheSignersAndHideTheIdNumbers()
    {
        await UpdateAsync();

        Assert.Equal(["AT1_P1", "", ""], _file.Column("leases.room"));
        Assert.Equal(["K1", "", ""], _file.Column("leases.tenant")); // the one the lease names
        Assert.Equal(["K2", "", ""], _file.Column("leases.others"));
        Assert.Equal(["********5678", "********9999", ""], _file.Column("tenants.identity_number"));
        Assert.Equal(["2 Test Street", "3 Test Street", ""], _file.Column("tenants.address"));
        Assert.Equal(["K2", "", ""], _file.Column("cards.tenant"));
        Assert.Equal(["********9999", "", ""], _file.Column("cards.number"));
        using XLWorkbook book = new XLWorkbook(_file.Path);
        Assert.Equal("********1234", book.DefinedNames.DefinedName("owner.identity_number").Ranges.First().FirstCell().GetString());
        Assert.DoesNotContain(book.Worksheets.SelectMany(sheet => sheet.CellsUsed()), cell => cell.GetString().Contains("0000000", StringComparison.Ordinal) && !cell.GetString().StartsWith("09", StringComparison.Ordinal) && !Guid.TryParse(cell.GetString(), out _));
    }

    [Fact]
    public async Task Update_SheetsToLookAt_ShowMoneyFilesAndHistory()
    {
        await UpdateAsync();

        Assert.Equal(["Sent", "", ""], _file.Column("invoices.status"));
        Assert.Equal(["3200000", "", ""], _file.Column("invoices.balance"));
        Assert.Equal(["Repair", "Electricity", ""], _file.Column("charges.name"));
        Assert.Equal(["", "2026-12-001", ""], _file.Column("charges.invoice"));
        Assert.Equal(["", "1000 → 1100 - (20 → 60)", ""], _file.Column("charges.meter"));
        Assert.Equal(["10000", "", ""], _file.Column("payments.amount"));
        Assert.Equal(["Lease paper", "", ""], _file.Column("files.document"));
        Assert.Equal(["Owner A, Tenant B, Tenant C", "", ""], _file.Column("files.holder"));
        Assert.Equal(["3", "", ""], _file.Column("files.size"));
        Assert.Equal(["2026-11-02 03:00", "", ""], _file.Column("files.saved_at"));
        // newest first, in the owner's time; what is gone has no name, and no id is shown
        Assert.Equal(["2026-11-02 01:30", "2026-11-01 09:00", "2026-11-01 08:00"], _file.Column("history.at"));
        Assert.Equal(["RemoveTenant", "SignLease", "New room"], _file.Column("history.command"));
        Assert.Equal(["", "Lease paper, Owner A", "AT1_P1"], _file.Column("history.target"));
    }

    [Fact]
    public async Task Update_Again_ChangesRowsInPlaceBesideTheOwnersColumns()
    {
        await UpdateAsync();
        _file.Edit(book =>
        {
            book.Worksheet("rooms").Cell(FakeWorkbook.FirstRow, 12).Value = "note on P1";
            book.Worksheet("rooms").Cell(FakeWorkbook.FirstRow + 1, 12).Value = "note on P2";
        });
        _housing.All.Rooms.Insert(0, Room("AT1_A0"));
        _housing.All.Rooms.Single(room => room.Code == "AT1_P2").Name = "Corner room";
        _housing.All.Rooms.Remove(_housing.All.Rooms.Single(room => room.Code == "AT1_P1"));

        Assert.Equal(WorkbookState.Written, await UpdateAsync());

        // P1 is gone: its row is emptied, and not given to another room while the note is there
        Assert.Equal(["", "P2", "A0"], _file.Column("rooms.code"));
        Assert.Equal(["", "Corner room", "Room AT1_A0"], _file.Column("rooms.name"));
        using XLWorkbook book = new XLWorkbook(_file.Path);
        Assert.Equal("note on P2", book.Worksheet("rooms").Cell(FakeWorkbook.FirstRow + 1, 12).GetString());
    }

    [Fact]
    public async Task Update_AColumnTheOwnerMoved_IsStillFound()
    {
        _file.Edit(book => book.Worksheet("areas").Column(1).InsertColumnsBefore(2));

        await UpdateAsync();

        using XLWorkbook book = new XLWorkbook(_file.Path);
        Assert.Equal("AT1", book.Worksheet("areas").Cell(FakeWorkbook.FirstRow, 3).GetString());
    }

    [Fact]
    public async Task Update_MoreRowsThanPrepared_CopiesTheLookAndTheFormulas()
    {
        _housing.All.Rooms.Add([Room("AT1_P3"), Room("AT1_P4")]);

        await UpdateAsync();

        Assert.Equal(["P1", "P2", "P3", "P4"], _file.Column("rooms.code", 4));
        Assert.Equal(["=A5&\"!\"", "=A6&\"!\"", "=A7&\"!\"", "=A8&\"!\""], _file.Column("rooms.check", 4));
        using XLWorkbook book = new XLWorkbook(_file.Path);
        Assert.True(book.FullCalculationOnLoad); // the formulas hold no result until Excel works them out
        Assert.Equal(XLColor.LightGray, book.Worksheet("rooms").Cell(FakeWorkbook.FirstRow + 3, 1).Style.Fill.BackgroundColor);
    }

    [Fact]
    public async Task Update_TenantsComeAndGo_EachKeepsTheirCode()
    {
        await UpdateAsync();
        string tenantD = Guid.CreateVersion7().ToString();
        _housing.All.Tenants.RemoveAt(0);
        _housing.All.Tenants.Insert(0, new TenantLine { Tenant = Tenant(tenantD, "D") });

        await UpdateAsync();

        Assert.Equal([("K2", TenantC), ("K3", tenantD)], _file.Column("tenants.code").Zip(_file.Column("tenants.id")).Where(pair => pair.First.Length > 0).Order());
    }

    [Fact]
    public async Task Update_ANewTenant_GetsTheNumberAfterTheHighest()
    {
        await UpdateAsync();
        _file.Edit(book => book.Worksheet("tenants").Cell(FakeWorkbook.FirstRow, 1).Value = "K7");
        // the owner's new code is confirmed: what was written last has it too
        File.Copy(_file.Path, Path.Combine(_file.Folder, HousingWorkbook.LastWrittenName), overwrite: true);
        _housing.All.Tenants.Add(new TenantLine { Tenant = Tenant(Guid.CreateVersion7().ToString(), "D") });

        await UpdateAsync();

        Assert.Equal(["K7", "K2", "K8"], _file.Column("tenants.code"));
    }

    [Fact]
    public async Task Update_TenantDetails_ComeFromTheirCardThenFromALeaseThatNamesThem()
    {
        Document card = _housing.All.Tenants[1].Tenant.Documents[0];
        _housing.All.Tenants[1].Tenant.Documents.RemoveAt(0); // only signed the lease that names the other
        _housing.All.Tenants[0].Tenant.Documents.Add(card);

        await UpdateAsync();

        Assert.Equal(["********9999", "", ""], _file.Column("tenants.identity_number"));
        Assert.Equal(["3 Test Street", "", ""], _file.Column("tenants.address"));
    }

    [Fact]
    public async Task Update_ARoomRemovedAndAnotherWithItsCode_ShowsBothEachTime()
    {
        Room removed = Room("AT1_P2");
        removed.RemovedOn = "2026-10-01";
        _housing.All.Rooms.Insert(0, removed);

        await UpdateAsync();
        await UpdateAsync();

        Assert.Equal(["P1", "P2", "P2"], _file.Column("rooms.code"));
        Assert.Equal(["", "", "2026-10-01 00:00"], _file.Column("rooms.removed_on"));
    }

    [Fact]
    public async Task Update_MoreRowsThanPrepared_CopiesNothingTheOwnerTyped()
    {
        await UpdateAsync();
        _file.Edit(book => book.Worksheet("residents").Cell(FakeWorkbook.FirstRow, 4).Value = new DateTime(2026, 11, 5));
        File.Copy(_file.Path, Path.Combine(_file.Folder, HousingWorkbook.LastWrittenName), overwrite: true);
        _housing.All.Tenants.Add(Enumerable.Range(1, 3).Select(_ => new TenantLine { Tenant = Tenant(Guid.CreateVersion7().ToString(), "D"), Room = "AT1_P2" }));

        await UpdateAsync();

        Assert.Equal(["2026-11-05 00:00", "", "", ""], _file.Column("residents.moved_in_on", 4));
        Assert.Equal(["AT1_P1", "AT1_P2", "AT1_P2", "AT1_P2"], _file.Column("residents.room", 4));
    }

    [Fact]
    public async Task Update_FewerRowsToLookAt_LeavesNoneBehind()
    {
        await UpdateAsync();
        _housing.All.History.RemoveAt(0);

        await UpdateAsync();

        Assert.Equal(["RemoveTenant", "SignLease", ""], _file.Column("history.command"));
    }

    [Fact]
    public async Task Update_TheOwnerChangedSomething_WritesNothing()
    {
        await UpdateAsync();
        _file.Edit(book => book.Worksheet("charge_types").Cell(FakeWorkbook.FirstRow, 5).Value = 4_000);
        byte[] before = await File.ReadAllBytesAsync(_file.Path);

        Assert.Equal(WorkbookState.Changed, await UpdateAsync());

        Assert.Equal(before, await File.ReadAllBytesAsync(_file.Path));
    }

    [Fact]
    public async Task Update_FilledInBeforeTheFirstTime_WritesNothing()
    {
        _file.Edit(book => book.DefinedNames.DefinedName("owner.last_name").Ranges.First().FirstCell().Value = "Owner");

        Assert.Equal(WorkbookState.Changed, await UpdateAsync());
    }

    [Fact]
    public async Task Update_SavedOrSortedWithoutAChange_Writes()
    {
        await UpdateAsync();
        _file.Edit(book => book.Worksheet("rooms").Range(FakeWorkbook.FirstRow, 1, FakeWorkbook.FirstRow + 1, 7).Sort(2, XLSortOrder.Descending));
        _file.Edit(book => book.Worksheet("history").Cell(FakeWorkbook.FirstRow, 3).Value = "typed on a sheet to look at");

        Assert.Equal(WorkbookState.Written, await UpdateAsync());

        Assert.Equal(["P2", "P1", ""], _file.Column("rooms.code"));
        Assert.Equal("", _file.Column("history.target")[0]);
    }

    [Fact]
    public async Task Update_OpenInExcelOrMissing_WritesNothing()
    {
        string mark = Path.Combine(_file.Folder, $"~${HousingWorkbook.FileName}");
        await File.WriteAllTextAsync(mark, "");
        Assert.Equal(WorkbookState.Open, await UpdateAsync());
        File.Delete(mark);

        _housing.WhileAsked = () => File.WriteAllText(mark, "");
        Assert.Equal(WorkbookState.Open, await UpdateAsync()); // opened while the service was asked
        File.Delete(mark);
        Assert.Equal(["", "", ""], _file.Column("rooms.code"));

        File.Delete(_file.Path);
        Assert.Equal(WorkbookState.Missing, await UpdateAsync());
    }

    [Fact]
    public async Task Update_SavedWhileTheServiceWasAsked_WritesNothing()
    {
        _housing.WhileAsked = () => _file.Edit(book => book.Worksheet("areas").Cell(FakeWorkbook.FirstRow, 1).Value = "BH1");

        Assert.Equal(WorkbookState.Changed, await UpdateAsync());

        Assert.Equal(["BH1", "", ""], _file.Column("areas.code"));
    }

    [Fact]
    public async Task Update_Written_OnlyTheWorkbookAndItsPrivateCopyAreLeft()
    {
        await UpdateAsync();

        Assert.Equal([HousingWorkbook.LastWrittenName, HousingWorkbook.FileName], Directory.GetFiles(_file.Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        foreach (string path in Directory.GetFiles(_file.Folder))
        {
            Assert.True(OperatingSystem.IsWindows() || File.GetUnixFileMode(path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite));
        }
    }

    private sealed class FakeQueries(Everything all) : Queries.QueriesClient
    {
        public Everything All { get; } = all;

        public string? AskedFor { get; private set; }

        public Action WhileAsked { get; set; } = () => { };

        public override AsyncUnaryCall<Everything> GetEverythingAsync(Empty request, Metadata? headers = null, DateTime? deadline = null, CancellationToken cancellationToken = default)
        {
            AskedFor = headers?.GetValue("owner-id");
            WhileAsked();
            return new AsyncUnaryCall<Everything>(Task.FromResult(All), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
        }
    }
}
