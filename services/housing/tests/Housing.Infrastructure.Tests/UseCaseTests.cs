namespace Housing.Infrastructure.Tests;

// fake people, places and numbers only; every command runs in its own context, like a real request
[Collection("postgres")]
public class UseCaseTests(PostgresFixture postgres)
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateOnly Nov1 = new DateOnly(2026, 11, 1);
    private static readonly DateOnly MoveInDay = new DateOnly(2026, 11, 20); // half of the period 5/11 to 4/12

    // the rooms of every set-up owner's area AT1
    private const string Room1 = "AT1_P1";
    private const string Room2 = "AT1_P2";

    private sealed record Month(Guid OwnerId, Guid AreaId, Guid RoomId, Guid TenantId, Guid LeaseId, Guid MeterId);

    private async Task<T> RunAsync<T>(Func<UseCases, Task<T>> command)
    {
        await using UseCases useCases = new UseCases(postgres);
        return await command(useCases);
    }

    private async Task RunAsync(Func<UseCases, Task> command)
    {
        await using UseCases useCases = new UseCases(postgres);
        await command(useCases);
    }

    private static Lease Lease(DateOnly startOn) => new(Guid.CreateVersion7(), "HD-001", startOn,
        new LeaseParty("Owner", "A", "000000000009", "0900000001", "9 Test Street"),
        new LeaseParty("Tenant", "A", "000000000001", "0911111111", "1 Test Street"),
        startOn, startOn.AddYears(1).AddDays(-1), 3_000_000m, 3_000_000m);

    // moves the neighbour in or out of Room 2 straight in the database: it has no lease, so the use cases refuse (128)
    private async Task MoveNeighbourAsync(Guid neighbourId, Action<Tenant, Room> move) =>
        await RunAsync(async u =>
        {
            Person neighbour = await u.Db.People.OfType<Tenant>().SingleAsync(person => person.Id == neighbourId);
            Guid ownerId = u.Db.Entry(neighbour).Property<Guid>("OwnerId").CurrentValue;
            Room room = await u.Db.Rooms.Include(item => item.Residents)
                .SingleAsync(item => item.Code == "P2" && EF.Property<Area>(item, "_area").OwnerId == ownerId);
            move((Tenant)neighbour, room);
            await u.Db.SaveChangesAsync();
        });

    // an owner with two rooms at 3,000,000 on its own electricity meter in Room 1, a lease for Room 1, and one resident moving into each room on 20/11
    private async Task<Month> SetUpAsync()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "A", "0900000001", None));
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(owner.Id, "Tenant", "A", None));
        await RunAsync(u => u.People.AddDocumentAsync(owner.Id, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"), None));
        Person neighbour = await RunAsync(u => u.People.AddTenantAsync(owner.Id, "Tenant", "B", None));
        Area area = await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "AT1", "Area 1", "1 Test Street", 5, 7, None));
        Room room = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, "AT1", "P1", "Room 1", RoomKind.Room, None));
        await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, "AT1", "P2", "Room 2", RoomKind.Room, None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, "AT1", "ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh", None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, "AT1", "TRASH", "Trash", ChargeMethod.PerRoom, 20_000m, null, None));
        Meter meter = await RunAsync(u => u.Invoices.AddMeterAsync(owner.Id, Room1, "ELEC", Nov1, 100, None));
        Document lease = await RunAsync(u => u.Rooms.SignLeaseAsync(owner.Id, Room1, [tenant.Id], Lease(Nov1), None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(owner.Id, Room1, "ELEC", MoveInDay, 110, None));
        await RunAsync(u => u.Rooms.MoveInAsync(owner.Id, tenant.Id, Room1, None));
        await MoveNeighbourAsync(neighbour.Id, (tenant, second) => tenant.MoveIn(second));
        return new Month(owner.Id, area.Id, room.Id, tenant.Id, lease.Id, meter.Id);
    }

    [Fact]
    public async Task MoveInThenNextPeriod_ThroughTheUseCases_BillsRentDepositFeesSharedMeterAndTab()
    {
        Month m = await SetUpAsync();

        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", 3_000_000m, MoveInDay, null, None));
        Invoice november = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Invoice novemberIssued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, "2026-11-001", 1_000_000m, MoveInDay, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 190, None));
        Charge late = await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "LATE", 50_000m, new DateOnly(2026, 11, 28), "3 days late", None));
        Invoice december = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 12, null, None));
        await RunAsync(u => u.Rooms.CancelChargeAsync(m.OwnerId, Room1, late.Id, "Waived", None));
        Invoice decemberIssued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 12, new DateOnly(2026, 12, 5), None));

        // half a period of rent (1,500,000) and of trash (10,000) + the deposit; no usage yet on a move-in invoice
        Assert.Equal(4_510_000m, novemberIssued.Total);
        Assert.Equal("2026-11-001", novemberIssued.Number);
        // rent + trash 20,000 + 80 kWh since the move-in (x 3,500) + the late payment
        Assert.Equal(3_350_000m, december.Total);
        // the late payment was cancelled on the draft
        Assert.Equal(3_300_000m, decemberIssued.Total);
        Assert.Equal("2026-12-001", decemberIssued.Number);
        await using HousingDbContext check = postgres.NewDb();
        Invoice paid = await check.Invoices.Include(invoice => invoice.Items).SingleAsync(invoice => invoice.Id == november.Id);
        Assert.Equal(3_510_000m, paid.Balance);
        Charge cancelled = await check.Charges.SingleAsync(item => item.Id == late.Id);
        Assert.Equal(ChargeStatus.Cancelled, cancelled.Status);
        Assert.Null(cancelled.InvoiceId);
        Assert.Equal(22, await check.AuditEntries.CountAsync(entry => entry.OwnerId == m.OwnerId));
    }

    [Fact]
    public async Task LimitChargeType_ThroughTheUseCases_IsKeptAndTheHousePaysNoWaterByHead()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "WATER", "Water", ChargeMethod.PerPerson, 30_000m, null, None));
        await RunAsync(u => u.Invoices.LimitChargeTypeAsync(m.OwnerId, "AT1", "water", [RoomKind.Kiosk, RoomKind.Room], None));

        Invoice asRoom = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Rooms.ChangeRoomKindAsync(m.OwnerId, Room1, RoomKind.House, None));
        Invoice asHouse = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, null, None));

        Assert.Equal(1_525_000m, asRoom.Total);   // half a period of rent, of trash and of one person's water
        Assert.Equal(1_510_000m, asHouse.Total);
        await using HousingDbContext check = postgres.NewDb();
        ChargeType water = await check.ChargeTypes.SingleAsync(type => type.Code == "WATER" && EF.Property<Guid>(type, "AreaId") == m.AreaId);
        Assert.Equal([RoomKind.Room, RoomKind.Kiosk], water.RoomKinds);
        Assert.Equal(RoomKind.House, (await check.Rooms.SingleAsync(room => room.Id == m.RoomId)).Kind);
    }

    [Fact]
    public async Task BillAndIssueArea_ThroughTheWorkflow_BillsTheRoomsGivenAndReportsTheOthers()
    {
        Month m = await SetUpAsync();
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0922222222"), None));
        await RunAsync(u => u.Rooms.AddRoomAsync(m.OwnerId, "AT1", "P3", "Room 3", RoomKind.Room, None));
        await RunAsync(u => u.Rooms.SignLeaseAsync(m.OwnerId, "AT1_P3", [tenant.Id], Lease(Nov1), None));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        DateOnly dec4 = new DateOnly(2026, 12, 4);
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>>
        {
            ["p1"] = [new BillLine("elec", 190), new BillLine("LATE", 50_000m, "3 days late")],
        };
        Dictionary<string, IReadOnlyList<BillLine>> nothing = new Dictionary<string, IReadOnlyList<BillLine>>();

        AreaBill bill = await RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, lines, None));
        AreaBill sentAgain = await RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, nothing, None));
        WorkflowException twice = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, lines, None)));
        IReadOnlyList<RoomInvoice> issued = await RunAsync(u => u.Billing.IssueAreaAsync(m.OwnerId, "AT1", 2026, 12, new DateOnly(2026, 12, 5), None));
        AreaBill later = await RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, nothing, None));
        WorkflowException afterIssue = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, lines, None)));
        Dictionary<string, IReadOnlyList<BillLine>> noMeter = new Dictionary<string, IReadOnlyList<BillLine>> { ["P3"] = [] };
        AreaBill rentOnly = await RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, noMeter, None));

        // AT1_P1: rent 3,000,000 + trash 20,000 + 80 kWh x 3,500 + the late payment; AT1_P3 has a lease but no data; AT1_P2 has no lease
        Invoice draft = Assert.Single(bill.Drafts, pair => pair.Key == Room1).Value;
        Assert.Equal(3_350_000m, draft.Total);
        Assert.Equal(["AT1_P3"], bill.NoData);
        Assert.Equal(draft.Id, sentAgain.Drafts[Room1].Id);
        Assert.Equal(WorkflowException.DraftExists, Assert.Single(twice.Problems).Error);
        Assert.Equal(("AT1_P1", "2026-12-001"), (Assert.Single(issued).RoomCode, Assert.Single(issued).Invoice.Number));
        Assert.Equal("2026-12-001", later.AlreadyIssued[Room1].Number);
        Assert.Equal(["AT1_P3"], later.NoData);
        Assert.Equal(WorkflowException.PeriodIssued, Assert.Single(afterIssue.Problems).Error);
        // a room with no meter is given with no lines: rent 3,000,000 + trash 20,000
        Assert.Equal(3_020_000m, rentOnly.Drafts["AT1_P3"].Total);
        Assert.Empty(rentOnly.NoData);
        await using HousingDbContext check = postgres.NewDb();
        Assert.Equal(2, await check.AuditEntries.CountAsync(entry => entry.OwnerId == m.OwnerId && entry.Command == "BillArea"));
        Assert.Equal(m.RoomId, (await check.AuditEntries.SingleAsync(entry => entry.OwnerId == m.OwnerId && entry.Command == "IssueArea")).TargetId);
    }

    // Room 2 is fed from Room 1's meter and has no lease, so its readings are recorded on their own
    private async Task PutRoom2BehindRoom1Async(Month m)
    {
        await RunAsync(u => u.Invoices.AddMeterAsync(m.OwnerId, Room2, "ELEC", Nov1, 500, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room2, "ELEC", MoveInDay, 502, None));
        await RunAsync(u => u.Invoices.PutMeterBehindAsync(m.OwnerId, Room2, "elec", "at1_p1", None));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
    }

    [Fact]
    public async Task MeterBehind_ThroughTheUseCases_IsTakenOffAndItsReadingIsKept()
    {
        Month m = await SetUpAsync();
        await PutRoom2BehindRoom1Async(m);
        DateOnly dec4 = new DateOnly(2026, 12, 4);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", dec4, 190, None));
        InvoiceException early = await Expect.RuleAsync<InvoiceException>(InvoiceException.MissingReading,
            () => RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 12, null, None)));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room2, "ELEC", dec4, 532, None));

        Invoice december = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 12, null, None));

        Assert.Contains("P2", early.Message, StringComparison.Ordinal);
        Assert.Equal(3_195_000m, december.Total); // rent + trash 20,000 + (80 - 30) kWh x 3,500
        await Expect.RuleAsync<InvoiceException>(InvoiceException.ReadingNotRemovable,
            () => RunAsync(u => u.Invoices.RemoveLastReadingAsync(m.OwnerId, Room2, "ELEC", None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.MeterBilled,
            () => RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room2, "ELEC", None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.MeterCannotBeBehind,
            () => RunAsync(u => u.Invoices.PutMeterBehindAsync(m.OwnerId, Room1, "ELEC", Room2, None)));
        Guid neighbourId = (await RunAsync(u => u.Queries.ListTenantsAsync(m.OwnerId, null, None))).Single(line => line.RoomCode == Room2).Tenant.Id;
        await MoveNeighbourAsync(neighbourId, (neighbour, room) => neighbour.MoveOut(room));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.MeterStillBehind, () => RunAsync(u => u.Rooms.RemoveRoomAsync(m.OwnerId, Room2, dec4, None)));
        await using HousingDbContext check = postgres.NewDb();
        Charge electricity = await check.Charges.SingleAsync(item => item.InvoiceId == december.Id && item.Unit == "kWh");
        Assert.Equal([(80, false), (30, true)], electricity.MeterSegments!.Select(segment => (segment.Usage, segment.Deducted)));
    }

    [Fact]
    public async Task BillArea_TheMainRoomGivenFirst_TakesOffTheReadingGivenAfterIt()
    {
        Month m = await SetUpAsync();
        await PutRoom2BehindRoom1Async(m);
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0922222222"), None));
        await RunAsync(u => u.Rooms.SignLeaseAsync(m.OwnerId, Room2, [tenant.Id], Lease(Nov1), None));
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>>
        {
            ["P1"] = [new BillLine("ELEC", 190)],
            ["P2"] = [new BillLine("ELEC", 532)],
        };

        AreaBill bill = await RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, new DateOnly(2026, 12, 4), lines, None));

        Assert.Equal(3_195_000m, bill.Drafts[Room1].Total);      // (80 - 30) kWh
        Assert.Equal(3_132_000m, bill.Drafts[Room2].Total);   // 32 kWh since the meter was installed
    }

    [Fact]
    public async Task BillArea_StepsBreakRules_ReportsEveryProblemAndSavesNothing()
    {
        Month m = await SetUpAsync();
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>>
        {
            ["P1"] = [new BillLine("ELEC", 105), new BillLine("GAS", 1), new BillLine("ELEC", 1.5m), new BillLine("LATE", 20_000m)],
            ["P2"] = [new BillLine("LATE", 20_000m)],
            ["P9"] = [new BillLine("ELEC", 200)],
        };

        WorkflowException failed = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 11, new DateOnly(2026, 11, 25), lines, None)));

        Assert.Equal(
            [("AT1_P1 ELEC", 324), ("AT1_P1 GAS", 312), ("AT1_P1 ELEC", 402), ("AT1_P2", 403), ("AT1_P9", 108)],
            failed.Problems.Select(problem => (problem.Where, problem.Error.Code)));
        await using HousingDbContext check = postgres.NewDb();
        Assert.False(await check.Invoices.AnyAsync(invoice => invoice.RoomId == m.RoomId));
        Assert.False(await check.Charges.AnyAsync(item => item.Amount == 20_000m && item.AddedOn == new DateOnly(2026, 11, 25)));
        Assert.Equal([100, 110], (await check.Meters.SingleAsync(meter => meter.Id == m.MeterId)).Readings.Select(reading => reading.Value));
        Assert.False(await check.AuditEntries.AnyAsync(entry => entry.OwnerId == m.OwnerId && entry.Command == "BillArea"));
    }

    [Fact]
    public async Task Purge_TwoYearsLater_DeletesWhatIsFinishedKeepsWhatIsOwed()
    {
        Month m = await SetUpAsync();
        DateOnly dec4 = new DateOnly(2026, 12, 4);
        DateOnly dec10 = new DateOnly(2026, 12, 10);
        // November paid in full; a late payment added then waived; December issued and never paid
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Invoice november = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, november.Total, MoveInDay, None));
        await RunAsync(u => u.Invoices.RecordImageAsync(m.OwnerId, november.Number!, $"{november.Number}.png", "2026-11", None));
        Charge waived = await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "LATE", 50_000m, new DateOnly(2026, 11, 28), null, None));
        await RunAsync(u => u.Rooms.CancelChargeAsync(m.OwnerId, Room1, waived.Id, "Waived", None));
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>> { ["P1"] = [new BillLine("ELEC", 190)] };
        await RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, lines, None));
        Invoice december = Assert.Single(await RunAsync(u => u.Billing.IssueAreaAsync(m.OwnerId, "AT1", 2026, 12, dec4, None))).Invoice;
        // tenant C signs for P3 with the paper scanned, never moves in, and the lease ends
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0922222222"), None));
        await RunAsync(u => u.Rooms.AddRoomAsync(m.OwnerId, "AT1", "P3", "Room 3", RoomKind.Room, None));
        Document paper = Lease(Nov1);
        paper.AddFile(new DocumentFile(Guid.CreateVersion7(), "application/pdf", 2_048, "fake-sha256",
            new FileLocation(LocationKind.Server, "/data/docs/lease-p3.pdf", new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero))));
        await RunAsync(u => u.Rooms.SignLeaseAsync(m.OwnerId, "AT1_P3", [tenant.Id], (Lease)paper, None));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, paper.Id, dec4, "Changed their mind", None));
        // P2 is pulled down; area AT2 and its only room are given up
        Room p2 = await RunAsync(u => u.Db.Rooms.Include(room => room.Residents)
            .SingleAsync(room => room.Code == "P2" && EF.Property<Area>(room, "_area").OwnerId == m.OwnerId));
        Guid neighbourId = Assert.Single(p2.Residents).Id;
        await MoveNeighbourAsync(neighbourId, (neighbour, second) => neighbour.MoveOut(second));

        await RunAsync(u => u.Rooms.RemoveRoomAsync(m.OwnerId, Room2, dec10, None));
        Area second = await RunAsync(u => u.Rooms.AddAreaAsync(m.OwnerId, "AT2", "Area 2", "2 Test Street", 5, 7, None));
        await RunAsync(u => u.Rooms.AddRoomAsync(m.OwnerId, "AT2", "Q1", "Room Q1", RoomKind.Room, None));
        await RunAsync(u => u.Rooms.RemoveRoomAsync(m.OwnerId, "AT2_Q1", dec10, None));
        await RunAsync(u => u.Rooms.RemoveAreaAsync(m.OwnerId, "AT2", dec10, None));

        Purge purge = await RunAsync(u => u.Retention.PurgeAsync(m.OwnerId, new DateOnly(2029, 1, 1), None));

        Assert.Equal((1, 2, 1, 1, 1), (purge.Invoices, purge.Rooms, purge.Areas, purge.Tenants, purge.Leases));
        Assert.Equal(["/data/docs/lease-p3.pdf"], purge.Files);
        Assert.Equal(["2026-11/2026-11-001.png"], purge.InvoiceImages);
        await using HousingDbContext check = postgres.NewDb();
        Assert.False(await check.Invoices.AnyAsync(invoice => invoice.Id == november.Id));
        Assert.True(await check.Invoices.AnyAsync(invoice => invoice.Id == december.Id));
        Assert.False(await check.Charges.AnyAsync(item => item.Id == waived.Id));
        Assert.Equal([190], (await check.Meters.SingleAsync(meter => meter.Id == m.MeterId)).Readings.Select(reading => reading.Value));
        Assert.False(await check.People.AnyAsync(person => person.Id == tenant.Id));
        Assert.True(await check.People.AnyAsync(person => person.Id == m.TenantId));
        // the neighbour never signed a lease, so nothing says when they left: they stay until the owner removes them
        Assert.True(await check.People.AnyAsync(person => person.Id == neighbourId));
        Assert.False(await check.Documents.AnyAsync(document => document.Id == paper.Id));
        Assert.True(await check.Documents.AnyAsync(document => document.Id == m.LeaseId));
        Assert.False(await check.Rooms.AnyAsync(room => room.Code == "P2" && EF.Property<Area>(room, "_area").OwnerId == m.OwnerId));
        Assert.False(await check.Areas.AnyAsync(area => area.Id == second.Id));
        Assert.Equal(["Purge"], await check.AuditEntries.Where(entry => entry.OwnerId == m.OwnerId).Select(entry => entry.Command).ToListAsync());
    }

    [Fact]
    public async Task TakeInThenMoveOut_ThroughTheWorkflows_DepositInAndBack()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "E", "0900000005", None));
        await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "AT1", "Area 1", "1 Test Street", 5, 7, None));
        await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, "AT1", "P2", "Room 2", RoomKind.Room, None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, "AT1", "ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh", None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, "AT1", "TRASH", "Trash", ChargeMethod.PerRoom, 20_000m, null, None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, "AT1", "REPAIR", "Repair", ChargeMethod.Manual, null, null, None));
        await RunAsync(u => u.Invoices.AddMeterAsync(owner.Id, "AT1_P2", "ELEC", Nov1, 1_000, None));
        Document card = new IdentityCard(Guid.CreateVersion7(), "000000000003", "Tenant", "C", new DateOnly(1999, 5, 1), "Female", "Vietnam",
            "Test Province", "3 Test Street", new DateOnly(2021, 6, 1), new DateOnly(2039, 5, 1));
        Newcomer[] newcomers = [new Newcomer("Tenant", "B", "0911111111"), new Newcomer("Tenant", "C", "0922222222", (IdentityCard)card)];

        TakenIn takenIn = await RunAsync(u => u.Tenancy.TakeInTenantAsync(owner.Id, "AT1_P2", MoveInDay, [], newcomers, Lease(MoveInDay),
            [new BillLine("ELEC", 1_200), new BillLine("PAPERWORK", 200_000m)], None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(owner.Id, "AT1_P2", 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(owner.Id, "2026-11-001", takenIn.Draft.Total, MoveInDay, None));
        Dictionary<string, IReadOnlyList<BillLine>> december = new Dictionary<string, IReadOnlyList<BillLine>> { ["P2"] = [new BillLine("ELEC", 1_290)] };
        await RunAsync(u => u.Billing.BillAreaAsync(owner.Id, "AT1", 2026, 12, new DateOnly(2026, 12, 4), december, None));
        Invoice decemberIssued = Assert.Single(await RunAsync(u => u.Billing.IssueAreaAsync(owner.Id, "AT1", 2026, 12, new DateOnly(2026, 12, 5), None))).Invoice;
        await RunAsync(u => u.Invoices.PayAsync(owner.Id, decemberIssued.Number!, decemberIssued.Total, new DateOnly(2026, 12, 6), None));
        DateOnly lastDay = new DateOnly(2027, 1, 4);

        Invoice draft = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(owner.Id, "AT1_P2", lastDay,
            [new BillLine("ELEC", 1_350), new BillLine("REPAIR", 300_000m, "broken window")], None));
        Invoice final = await RunAsync(u => u.Tenancy.MoveOutAsync(owner.Id, "AT1_P2", lastDay, "The contract ran out", "Deposit sent by bank transfer", None));

        // move-in: half a period of rent (1,500,000) and trash (10,000) + the deposit + the papers
        Assert.Equal(4_710_000m, takenIn.Draft.Total);
        Assert.Equal(2, takenIn.Tenants.Count);
        // December: rent + trash + 90 kWh x 3,500
        Assert.Equal(3_335_000m, decemberIssued.Total);
        // final: 60 kWh x 3,500 + the window - the deposit back
        Assert.Equal(-2_490_000m, draft.Total);
        Assert.Equal(("2026-12-002", 0m), (final.Number, final.Balance));
        await using HousingDbContext check = postgres.NewDb();
        Invoice stored = await check.Invoices.Include(invoice => invoice.Items).SingleAsync(invoice => invoice.Id == final.Id);
        Assert.Equal(-2_490_000m, Assert.Single(stored.Payments).Amount);
        Assert.Equal("Deposit sent by bank transfer", stored.Note);
        Document lease = await check.Documents.OfType<Lease>().SingleAsync(document => document.Id == takenIn.Lease.Id);
        Assert.Equal(lastDay, ((Lease)lease).EndedOn);
        List<Guid> tenantIds = takenIn.Tenants.Select(tenant => tenant.Id).ToList();
        Assert.All(await check.People.OfType<Tenant>().Where(tenant => tenantIds.Contains(tenant.Id)).ToListAsync(), tenant => Assert.Null(tenant.RoomId));
        Person withCard = await check.People.Include(person => person.Documents).SingleAsync(person => person.Id == takenIn.Tenants[1].Id);
        Assert.Contains(withCard.Documents, document => document.Id == card.Id);
    }

    [Fact]
    public async Task TenancyWorkflows_BrokenRules_ReportedAndNothingSaved()
    {
        Month m = await SetUpAsync();
        Newcomer[] badPhone = [new Newcomer("Tenant", "X", "not a phone")];

        WorkflowException people = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.TakeInTenantAsync(m.OwnerId, Room2, MoveInDay, [Guid.CreateVersion7()], badPhone, Lease(MoveInDay), [], None)));
        WorkflowException let = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.TakeInTenantAsync(m.OwnerId, Room1, MoveInDay, [], [new Newcomer("Tenant", "Y", "0933333333")], Lease(MoveInDay), [], None)));
        WorkflowException midPeriod = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, new DateOnly(2026, 12, 10), [], None)));
        WorkflowException noLease = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room2, new DateOnly(2026, 12, 4), [], None)));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        WorkflowException owes = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, new DateOnly(2026, 12, 4), "Moved out", null, None)));

        Assert.Equal([PersonException.PersonNotFound, PersonException.ContactValueInvalid], people.Problems.Select(problem => problem.Error));
        Assert.Equal(RoomException.RoomAlreadyLet, Assert.Single(let.Problems).Error);
        Assert.Equal(WorkflowException.NotPeriodEnd, Assert.Single(midPeriod.Problems).Error);
        Assert.Equal(WorkflowException.RoomNotLet, Assert.Single(noLease.Problems).Error);
        Assert.Equal([WorkflowException.NoFinalDraft, WorkflowException.RoomOwes], owes.Problems.Select(problem => problem.Error));
        await using HousingDbContext check = postgres.NewDb();
        Assert.False(await check.AuditEntries.AnyAsync(entry => entry.OwnerId == m.OwnerId && entry.Command.StartsWith("TakeIn")));
        Assert.Equal(1, await check.Documents.OfType<Lease>().CountAsync(lease => lease.RoomId == m.RoomId));
    }

    [Fact]
    public async Task Queries_AnswerTheOwnersQuestions_AndOnlyForTheirData()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Invoice november = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, 1_000_000m, MoveInDay, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 190, None));
        Invoice december = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 12, null, None));
        Document card = new IdentityCard(Guid.CreateVersion7(), "000000000001", "Tenant", "A", new DateOnly(1998, 3, 15), "Male", "Vietnam",
            "Test Province", "1 Test Street", new DateOnly(2021, 6, 1), new DateOnly(2026, 12, 20));
        Document registration = new ResidenceRegistration(Guid.CreateVersion7(), "Tenant", "A", "000000000001", new DateOnly(1998, 3, 15),
            "1 Test Street", Nov1, new DateOnly(2027, 5, 1), "Ward police", Nov1);
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, m.TenantId, card, None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, m.TenantId, registration, None));
        Person other = await RunAsync(u => u.People.AddOwnerAsync("Owner", "B", "0900000002", None));

        IReadOnlyList<Area> areas = await RunAsync(u => u.Queries.ListAreasAsync(m.OwnerId, None));
        AreaOverview area = await RunAsync(u => u.Queries.GetAreaAsync(m.OwnerId, "at1", None));
        RoomOverview room = await RunAsync(u => u.Queries.GetRoomAsync(m.OwnerId, Room1, None));
        Invoice byNumber = await RunAsync(u => u.Queries.GetInvoiceAsync(m.OwnerId, "2026-11-001", None));
        Invoice draft = await RunAsync(u => u.Queries.GetDraftAsync(m.OwnerId, Room1, 2026, 12, None));
        IReadOnlyList<RoomInvoice> unpaid = await RunAsync(u => u.Queries.ListUnpaidAsync(m.OwnerId, null, null, None));
        IReadOnlyList<RoomInvoice> lateOnDueDay = await RunAsync(u => u.Queries.ListUnpaidAsync(m.OwnerId, "AT1", november.DueOn, None));
        IReadOnlyList<RoomInvoice> lateNextDay = await RunAsync(u => u.Queries.ListUnpaidAsync(m.OwnerId, "AT1", november.DueOn!.Value.AddDays(1), None));
        IReadOnlyList<ExpiringPaper> december20 = await RunAsync(u => u.Queries.ListExpiringAsync(m.OwnerId, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), None));
        IReadOnlyList<ExpiringPaper> nextYear = await RunAsync(u => u.Queries.ListExpiringAsync(m.OwnerId, new DateOnly(2027, 4, 1), new DateOnly(2027, 10, 31), None));
        IReadOnlyList<TenantLine> tenants = await RunAsync(u => u.Queries.ListTenantsAsync(m.OwnerId, "AT1", None));

        Assert.Equal(["AT1"], areas.Select(item => item.Code));
        Assert.Equal(["P1", "P2"], area.Rooms.Select(item => item.Code));
        Assert.Equal([m.RoomId], area.LetRoomIds);
        Assert.Equal([1, 1], area.Rooms.Select(item => item.Residents.Count));
        Assert.Equal(m.LeaseId, room.Lease!.Id);
        Assert.Equal(190, room.Room.Meters.Single().Readings[^1].Value);
        Assert.Equal(new HashSet<Guid> { november.Id, december.Id }, room.Room.Invoices.Select(item => item.Id).ToHashSet());
        Assert.Equal((november.Total, 1_000_000m), (byNumber.Total, byNumber.Paid));
        Assert.Equal(december.Id, draft.Id);
        Assert.Equal((Room1, november.Id), (Assert.Single(unpaid).RoomCode, unpaid[0].Invoice.Id));
        Assert.Empty(lateOnDueDay);
        Assert.Single(lateNextDay);
        Assert.Equal(card.Id, Assert.Single(december20).Paper.Id);
        Assert.Equal([registration.Id, m.LeaseId], nextYear.Select(paper => paper.Paper.Id));
        Assert.Equal(Room1, nextYear[1].RoomCode);
        Assert.Equal([m.TenantId], nextYear[1].Holders.Select(holder => holder.Id));
        Assert.Equal([Room1, Room2], tenants.Select(line => line.RoomCode));
        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound, () => RunAsync(u => u.Queries.GetRoomAsync(other.Id, Room1, None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.InvoiceNotFound, () => RunAsync(u => u.Queries.GetInvoiceAsync(other.Id, "2026-11-001", None)));
        Assert.Empty(await RunAsync(u => u.Queries.ListTenantsAsync(other.Id, null, None)));
        Assert.Empty(await RunAsync(u => u.Queries.ListUnpaidAsync(other.Id, null, null, None)));

        // paid in full, it leaves the list: the database filters on the balance
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, november.Total - 1_000_000m, MoveInDay, None));
        Assert.Empty(await RunAsync(u => u.Queries.ListUnpaidAsync(m.OwnerId, null, null, None)));
    }

    [Fact]
    public async Task RemoveRoom_ThroughTheUseCases_DeletesItsMetersKeepsItsInvoices()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "A", "0900000001", None));
        await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "AT1", "Area 1", "1 Test Street", 5, 7, None));
        Room room = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, "AT1", "P5", "Room 5", RoomKind.Room, None));
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(owner.Id, "Tenant", "A", None));
        await RunAsync(u => u.People.AddDocumentAsync(owner.Id, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"), None));
        await RunAsync(u => u.Rooms.SignLeaseAsync(owner.Id, "AT1_P5", [tenant.Id], Lease(Nov1), None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, "AT1", "ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh", None));
        Meter meter = await RunAsync(u => u.Invoices.AddMeterAsync(owner.Id, "AT1_P5", "ELEC", Nov1, 100, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(owner.Id, "AT1_P5", "ELEC", new DateOnly(2026, 12, 4), 150, None));
        await RunAsync(u => u.Rooms.AddChargeAsync(owner.Id, "AT1_P5", "LATE", 50_000m, Nov1, null, None));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(owner.Id, "AT1_P5", 2026, 11, null, None));
        Invoice invoice = await RunAsync(u => u.Invoices.IssueInvoiceAsync(owner.Id, "AT1_P5", 2026, 11, new DateOnly(2026, 12, 5), None));

        await RunAsync(u => u.Rooms.RemoveRoomAsync(owner.Id, "AT1_P5", new DateOnly(2027, 1, 15), None));

        await using HousingDbContext check = postgres.NewDb();
        Room removed = await check.Rooms.SingleAsync(item => item.Id == room.Id);
        Assert.Equal(new DateOnly(2027, 1, 15), removed.RemovedOn);
        Assert.False(await check.Meters.AnyAsync(item => item.Id == meter.Id));
        Assert.Equal(0, await check.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM meter_readings WHERE meter_id = {meter.Id}").SingleAsync());
        Assert.True(await check.Invoices.AnyAsync(item => item.Id == invoice.Id));
        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound,
            () => RunAsync(u => u.Rooms.AddChargeAsync(owner.Id, "AT1_P5", "LATE", 10_000m, Nov1, null, None)));
        Room again = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, "AT1", "P5", "Room 5, rebuilt", RoomKind.Room, None));
        Assert.NotEqual(room.Id, again.Id);
    }

    [Fact]
    public async Task RemoveBillingMistakes_ThroughTheUseCases_DeletesTheRowsKeepsIssuedCharges()
    {
        Month m = await SetUpAsync();
        ChargeType repair = await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "REPAIR", "Repair", ChargeMethod.Manual, null, null, None));
        Charge fix = await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "REPAIR", 50_000m, MoveInDay, null, None));
        Invoice november = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Payment wrong = await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, "2026-11-001", 1_000_000m, MoveInDay, None));

        await RunAsync(u => u.Invoices.RemovePaymentAsync(m.OwnerId, "2026-11-001", wrong.Id, None));
        await RunAsync(u => u.Invoices.RemoveChargeTypeAsync(m.OwnerId, "AT1", "REPAIR", None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 1_900, None));
        await RunAsync(u => u.Invoices.RemoveLastReadingAsync(m.OwnerId, Room1, "ELEC", None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 190, None));
        Invoice december = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 12, null, None));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 12, None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "WATER", "Water", ChargeMethod.Metered, 15_000m, "m3", None));
        Meter mistake = await RunAsync(u => u.Invoices.AddMeterAsync(m.OwnerId, Room2, "WATER", Nov1, 0, None));
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room2, "WATER", None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "NET", "Internet", ChargeMethod.PerRoom, 100_000m, null, None));
        await RunAsync(u => u.Rooms.SetRoomPriceAsync(m.OwnerId, Room1, "NET", 80_000m, None));
        await RunAsync(u => u.Rooms.RemoveRoomPriceAsync(m.OwnerId, Room1, "NET", None));

        await using HousingDbContext check = postgres.NewDb();
        Assert.Empty((await check.Invoices.SingleAsync(invoice => invoice.Id == november.Id)).Payments);
        Assert.False(await check.ChargeTypes.AnyAsync(type => type.Id == repair.Id));
        Charge issued = await check.Charges.SingleAsync(item => item.Id == fix.Id);
        Assert.Equal(("Repair", ChargeStatus.Issued), (issued.Name, issued.Status));
        Assert.Equal([100, 110, 190], (await check.Meters.SingleAsync(meter => meter.Id == m.MeterId)).Readings.Select(reading => reading.Value));
        Assert.False(await check.Invoices.AnyAsync(invoice => invoice.Id == december.Id));
        Assert.False(await check.Meters.AnyAsync(meter => meter.Id == mistake.Id));
        Room room = await check.Rooms.Include("_area.ChargeTypes").SingleAsync(item => item.Id == m.RoomId);
        Assert.Equal([3_000_000m, 3_000_000m], room.Prices.Values);
        await Expect.RuleAsync<RoomException>(RoomException.PriceFromLease,
            () => RunAsync(u => u.Rooms.RemoveRoomPriceAsync(m.OwnerId, Room1, "DEPOSIT", None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.ChargeTypeInUse,
            () => RunAsync(u => u.Invoices.RemoveChargeTypeAsync(m.OwnerId, "AT1", "ELEC", None)));
    }

    [Fact]
    public async Task RemovePeopleAndPapers_ThroughTheUseCases_OnlyWhenNothingDependsOnThem()
    {
        Month m = await SetUpAsync();
        Document card = new IdentityCard(Guid.CreateVersion7(), "000000000001", "Tenant", "A", new DateOnly(1998, 3, 15), "Male", "Vietnam",
            "Test Province", "1 Test Street", new DateOnly(2021, 6, 1), new DateOnly(2038, 3, 15));
        DocumentFile scan = new DocumentFile(Guid.CreateVersion7(), "image/jpeg", 1_024, "fake-sha256",
            new FileLocation(LocationKind.Server, "/data/docs/card.jpg", new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero)));
        card.AddFile(scan);
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, m.TenantId, card, None));

        await RunAsync(u => u.People.RemoveFileAsync(m.OwnerId, card.Id, scan.Id, None));
        await RunAsync(u => u.People.RemoveDocumentAsync(m.OwnerId, card.Id, None));
        await Expect.RuleAsync<PersonException>(PersonException.TenantLivesInRoom, () => RunAsync(u => u.People.RemoveTenantAsync(m.OwnerId, m.TenantId, None)));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        await Expect.RuleAsync<PersonException>(PersonException.TenantOnLeaseInForce, () => RunAsync(u => u.People.RemoveTenantAsync(m.OwnerId, m.TenantId, None)));
        await Expect.RuleAsync<RoomException>(RoomException.LeaseInForce, () => RunAsync(u => u.People.RemoveDocumentAsync(m.OwnerId, m.LeaseId, None)));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, new DateOnly(2026, 12, 4), "The tenant moved out", None));
        await RunAsync(u => u.People.RemoveTenantAsync(m.OwnerId, m.TenantId, None));

        await using HousingDbContext check = postgres.NewDb();
        Assert.False(await check.Set<DocumentFile>().AnyAsync(file => file.Id == scan.Id));
        Assert.False(await check.Documents.AnyAsync(document => document.Id == card.Id));
        Assert.False(await check.People.AnyAsync(person => person.Id == m.TenantId));
        Person owner = await check.People.Include(person => person.Documents).SingleAsync(person => person.Id == m.OwnerId);
        Assert.Contains(owner.Documents, document => document.Id == m.LeaseId);

        await RunAsync(u => u.People.RemoveDocumentAsync(m.OwnerId, m.LeaseId, None));
        Assert.False(await check.Documents.AnyAsync(document => document.Id == m.LeaseId));
        await Expect.RuleAsync<PersonException>(PersonException.OwnerHasData, () => RunAsync(u => u.People.RemoveOwnerAsync(m.OwnerId, None)));
        await Expect.RuleAsync<RoomException>(RoomException.AreaHasRoomsInUse, () => RunAsync(u => u.Rooms.RemoveAreaAsync(m.OwnerId, "AT1", Nov1, None)));
    }

    [Fact]
    public async Task RemoveOwner_NothingLeft_DeletesThemAndTheirPhone()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "C", "0900000003", None));
        Area area = await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "AT9", "Area 9", "9 Test Street", 5, 7, None));
        await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, "AT9", "P1", "Room 1", RoomKind.Room, None));
        await RunAsync(u => u.Rooms.RemoveRoomAsync(owner.Id, "AT9_P1", Nov1, None));
        await RunAsync(u => u.Rooms.RemoveAreaAsync(owner.Id, "AT9", Nov1, None));
        Guid phoneId = owner.Documents[0].Id;

        await Expect.RuleAsync<PersonException>(PersonException.OwnerHasData, () => RunAsync(u => u.People.RemoveOwnerAsync(owner.Id, None)));
        await using HousingDbContext check = postgres.NewDb();
        Assert.Equal(Nov1, (await check.Areas.SingleAsync(item => item.Id == area.Id)).RemovedOn);

        Person alone = await RunAsync(u => u.People.AddOwnerAsync("Owner", "D", "0900000004", None));
        Guid alonePhoneId = alone.Documents[0].Id;
        await RunAsync(u => u.People.RemoveOwnerAsync(alone.Id, None));
        Assert.False(await check.People.AnyAsync(person => person.Id == alone.Id));
        Assert.False(await check.Documents.AnyAsync(document => document.Id == alonePhoneId));
        Assert.True(await check.Documents.AnyAsync(document => document.Id == phoneId));
    }

    [Fact]
    public async Task AnotherOwner_CannotSeeTheRoomTheTenantOrTheLease()
    {
        Month m = await SetUpAsync();
        Person other = await RunAsync(u => u.People.AddOwnerAsync("Owner", "B", "0900000002", None));

        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound,
            () => RunAsync(u => u.Rooms.AddChargeAsync(other.Id, Room1, "LATE", 100_000m, Nov1, null, None)));
        await Expect.RuleAsync<PersonException>(PersonException.PersonNotFound,
            () => RunAsync(u => u.Rooms.MoveOutAsync(other.Id, m.TenantId, None)));
        await Expect.RuleAsync<RoomException>(RoomException.LeaseNotFound,
            () => RunAsync(u => u.Rooms.EndLeaseAsync(other.Id, m.LeaseId, Nov1, "Moved out", None)));
        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound,
            () => RunAsync(u => u.Invoices.RecordReadingAsync(other.Id, Room1, "ELEC", Nov1, 200, None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.InvoiceNotFound,
            () => RunAsync(u => u.Invoices.PayAsync(other.Id, "2026-11-001", 100_000m, Nov1, None)));
    }

    [Fact]
    public async Task AddRoom_SameCodeDifferentCase_IsADuplicate()
    {
        Month m = await SetUpAsync();

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateRoomCode,
            () => RunAsync(u => u.Rooms.AddRoomAsync(m.OwnerId, "at1", "p1", "Room 1 again", RoomKind.Room, None)));
    }

    [Fact]
    public async Task ChangeCodesAndNames_ThroughTheUseCases_TheRoomIsFoundByItsNewCode()
    {
        Month m = await SetUpAsync();

        await RunAsync(u => u.Rooms.ChangeAreaCodeAsync(m.OwnerId, "AT1", "AT01", None));
        await RunAsync(u => u.Rooms.RenameAreaAsync(m.OwnerId, "AT01", "Riverside 1", None));
        await RunAsync(u => u.Rooms.ChangeRoomCodeAsync(m.OwnerId, "AT01_P1", "P01", None));
        await RunAsync(u => u.Rooms.RenameRoomAsync(m.OwnerId, "AT01_P01", "Room 1, ground floor", None));
        await RunAsync(u => u.Invoices.ChangeChargeTypeCodeAsync(m.OwnerId, "AT01", "ELEC", "POWER", None));
        await RunAsync(u => u.Invoices.RenameChargeTypeAsync(m.OwnerId, "AT01", "POWER", "Power", None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, "at01_p01", "power", new DateOnly(2026, 12, 4), 190, None));

        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound,
            () => RunAsync(u => u.Rooms.RenameRoomAsync(m.OwnerId, Room1, "Old code", None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.LeaseTypeFixed,
            () => RunAsync(u => u.Invoices.ChangeChargeTypeCodeAsync(m.OwnerId, "AT01", "RENT", "MONTHLY", None)));
        await using HousingDbContext check = postgres.NewDb();
        Room room = await check.Rooms.Include("_area").Include(item => item.Meters).SingleAsync(item => item.Id == m.RoomId);
        Assert.Equal(("AT01", "Riverside 1", "P01", "Room 1, ground floor"), (room.Area.Code, room.Area.Name, room.Code, room.Name));
        Assert.Equal(190, room.Meters[0].Readings[^1].Value);
    }

    [Fact]
    public async Task ReplaceMeter_ThroughTheUseCases_RetiresTheOldOneInTheSameRoom()
    {
        Month m = await SetUpAsync();

        Meter replacement = await RunAsync(u => u.Invoices.ReplaceMeterAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 11, 25), 140, 0, None));

        await using HousingDbContext check = postgres.NewDb();
        Room room = await check.Rooms.Include(item => item.Meters).SingleAsync(item => item.Id == m.RoomId);
        Assert.Equal([m.MeterId, replacement.Id], room.Meters.Select(meter => meter.Id));
        Assert.False(room.Meters[0].IsInUse);
        Assert.True(room.Meters[1].IsInUse);
    }

    [Fact]
    public async Task MoveOut_ThroughTheUseCases_FinalInvoiceGivesTheDepositBack()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", 3_000_000m, MoveInDay, null, None));
        Invoice moveIn = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Invoice issued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, issued.Number!, issued.Balance, MoveInDay, None));
        DateOnly lastDay = new DateOnly(2026, 12, 4);

        // the final invoice is the same period again: usage since the move-in, and the deposit given back as a charge
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", lastDay, 190, None));
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", -3_000_000m, lastDay, "given back at move-out", None));
        Invoice final = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, null, None));
        Invoice finalIssued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, lastDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, finalIssued.Number!, final.Total, lastDay, None));
        await RunAsync(u => u.Invoices.WriteNoteAsync(m.OwnerId, "2026-11-002", "Deposit sent back by bank transfer", None));
        await RunAsync(u => u.Invoices.RecordImageAsync(m.OwnerId, "2026-11-002", "2026-11-002.png", "2026-11", None));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, lastDay, "Moved out", None));

        // 80 kWh x 3,500 - 3,000,000 deposit
        Assert.Equal(-2_720_000m, final.Total);
        await using HousingDbContext check = postgres.NewDb();
        Invoice stored = await check.Invoices.Include(invoice => invoice.Items).SingleAsync(invoice => invoice.Id == final.Id);
        Assert.True(stored.IsPaid);
        Assert.Equal(-2_720_000m, stored.Payments.Single().Amount);
        Assert.Equal("Deposit sent back by bank transfer", stored.Note);
        Assert.Equal(("2026-11-002.png", "2026-11"), (stored.ImageFileName, stored.ImagePath));
        Person tenant = await check.People.OfType<Tenant>().SingleAsync(person => person.Id == m.TenantId);
        Document lease = await check.Documents.OfType<Lease>().SingleAsync(document => document.Id == m.LeaseId);
        Assert.Null(((Tenant)tenant).RoomId);
        Assert.Equal("Moved out", ((Lease)lease).EndReason);
    }

    [Fact]
    public async Task IdentityCardWithFile_BackupAddedThenServerCopyRemoved_KeepsTheBackup()
    {
        Month m = await SetUpAsync();
        Document card = new IdentityCard(Guid.CreateVersion7(), "000000000001", "Tenant", "A", new DateOnly(1998, 3, 15), "Male", "Vietnam",
            "Test Province", "1 Test Street", new DateOnly(2021, 6, 1), new DateOnly(2038, 3, 15));
        DocumentFile file = new DocumentFile(Guid.CreateVersion7(), "image/jpeg", 1_024, "fake-sha256",
            new FileLocation(LocationKind.Server, "/data/docs/card.jpg", new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero)));

        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, m.TenantId, card, None));
        await RunAsync(u => u.People.AddFileAsync(m.OwnerId, card.Id, file, None));
        await RunAsync(u => u.People.AddFileLocationAsync(m.OwnerId, card.Id, file.Id,
            new FileLocation(LocationKind.Backup, "/backup/docs/card.jpg", new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero)), None));
        await RunAsync(u => u.People.RemoveFileLocationAsync(m.OwnerId, card.Id, file.Id, "/data/docs/card.jpg", None));

        await using HousingDbContext check = postgres.NewDb();
        Document stored = await check.Documents.OfType<IdentityCard>().Include(document => document.Files).SingleAsync(document => document.Id == card.Id);
        Assert.Equal(("Tenant", "A"), (((IdentityCard)stored).LastName, ((IdentityCard)stored).FirstName));
        Assert.Equal(LocationKind.Backup, Assert.Single(Assert.Single(stored.Files).Locations).Kind);
    }

    [Fact]
    public async Task MoveTenantOut_RoomNotSettled_RefusedUntilPaid()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Invoice issued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));

        await Expect.RuleAsync<RoomException>(RoomException.RoomNotSettled, () => RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None)));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, issued.Number!, issued.Total, MoveInDay, None));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));

        await using HousingDbContext check = postgres.NewDb();
        Person tenant = await check.People.OfType<Tenant>().SingleAsync(person => person.Id == m.TenantId);
        Assert.Null(((Tenant)tenant).RoomId);
    }

    [Fact]
    public async Task MoveOutWorkflow_ChargeAddedAfterTheFinalDraft_RefusedAndNothingSaved()
    {
        Month m = await SetUpAsync();
        DateOnly lastDay = new DateOnly(2026, 12, 4);
        Invoice draft = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, lastDay, [new BillLine("ELEC", 190)], None));
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "LATE", 300_000m, lastDay, "broken window", None));

        WorkflowException refused = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, lastDay, "Moved out", null, None)));

        Assert.Equal([RoomException.RoomNotSettled], refused.Problems.Select(problem => problem.Error));
        await using HousingDbContext check = postgres.NewDb();
        Assert.Equal(InvoiceStatus.Draft, (await check.Invoices.SingleAsync(invoice => invoice.Id == draft.Id)).Status);
        Person tenant = await check.People.OfType<Tenant>().SingleAsync(person => person.Id == m.TenantId);
        Assert.Equal(m.RoomId, ((Tenant)tenant).RoomId);
    }

    [Fact]
    public async Task Purge_RemovedRoomWithTwoUnpaidInvoicesThatCancelOut_KeepsBothUntilPaid()
    {
        Month m = await SetUpAsync();
        DateOnly lastDay = new DateOnly(2026, 12, 4);
        DateOnly twoYearsLater = new DateOnly(2029, 1, 5);
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        Invoice first = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", lastDay, 190, None));
        // 80 kWh x 3,500 is on the second invoice too, so the credit covers both
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", -first.Total - 280_000m, lastDay, null, None));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, null, None));
        Invoice second = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, lastDay, None));
        Assert.Equal(-first.Total, second.Total);
        Payment paid = await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, first.Number!, first.Total, lastDay, None));
        Payment paidBack = await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, second.Number!, second.Total, lastDay, None));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, lastDay, "Moved out", None));
        // Room 2's meter is behind this room's, which does not keep the room
        Meter behind = await RunAsync(u => u.Invoices.AddMeterAsync(m.OwnerId, Room2, "ELEC", lastDay, 0, None));
        await RunAsync(u => u.Invoices.PutMeterBehindAsync(m.OwnerId, Room2, "ELEC", Room1, None));
        await RunAsync(u => u.Rooms.RemoveRoomAsync(m.OwnerId, Room1, lastDay, None));
        // both payments were recorded by mistake
        await RunAsync(u => u.Invoices.RemovePaymentAsync(m.OwnerId, first.Number!, paid.Id, None));
        await RunAsync(u => u.Invoices.RemovePaymentAsync(m.OwnerId, second.Number!, paidBack.Id, None));

        Purge kept = await RunAsync(u => u.Retention.PurgeAsync(m.OwnerId, twoYearsLater, None));
        Assert.Equal((0, 0), (kept.Invoices, kept.Rooms));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, first.Number!, first.Total, twoYearsLater, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, second.Number!, second.Total, twoYearsLater, None));
        Purge gone = await RunAsync(u => u.Retention.PurgeAsync(m.OwnerId, twoYearsLater, None));

        Assert.Equal((2, 1), (gone.Invoices, gone.Rooms));
        await using HousingDbContext check = postgres.NewDb();
        Assert.Null((await check.Meters.SingleAsync(meter => meter.Id == behind.Id)).BehindRoomId);
    }

    [Fact]
    public async Task MoveTenantInAndOut_RoomWithoutALease_Refused()
    {
        Month m = await SetUpAsync();
        Person guest = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        Guid neighbourId = (await RunAsync(u => u.Queries.ListTenantsAsync(m.OwnerId, null, None))).Single(line => line.RoomCode == Room2).Tenant.Id;

        await Expect.RuleAsync<RoomException>(RoomException.RoomHasNoLease, () => RunAsync(u => u.Rooms.MoveInAsync(m.OwnerId, guest.Id, Room2, None)));
        await Expect.RuleAsync<RoomException>(RoomException.RoomHasNoLease, () => RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, neighbourId, None)));
    }

    [Fact]
    public async Task MoveTenantOut_SharedRoom_OnlyTheOneNotOnTheLeaseLeaves()
    {
        Month m = await SetUpAsync();
        Person guest = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.Rooms.MoveInAsync(m.OwnerId, guest.Id, Room1, None));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, MoveInDay, None));

        await Expect.RuleAsync<RoomException>(RoomException.LeaseholderLeavesOthers, () => RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None)));
        // the one who shares the room leaves although the room owes; then the last one is held by the unpaid invoice
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, guest.Id, None));
        await Expect.RuleAsync<RoomException>(RoomException.RoomNotSettled, () => RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None)));

        await using HousingDbContext check = postgres.NewDb();
        Room room = await check.Rooms.Include(item => item.Residents).SingleAsync(item => item.Id == m.RoomId);
        Assert.Equal(m.TenantId, Assert.Single(room.Residents).Id);
    }

    [Fact]
    public async Task MoveOutWorkflow_SharedRoom_EveryoneLeavesThenTheOtherSignsANewLease()
    {
        Month m = await SetUpAsync();
        DateOnly lastDay = new DateOnly(2026, 12, 4);
        DateOnly nextDay = new DateOnly(2026, 12, 5);
        Person guest = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, guest.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0922222222"), None));
        await RunAsync(u => u.Rooms.MoveInAsync(m.OwnerId, guest.Id, Room1, None));

        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, lastDay, [new BillLine("ELEC", 190)], None));
        await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, lastDay, "Tenant A leaves, C stays", null, None));
        TakenIn again = await RunAsync(u => u.Tenancy.TakeInTenantAsync(
            m.OwnerId, Room1, nextDay, [guest.Id], [], Lease(nextDay), [new BillLine("ELEC", 190)], None));

        await using HousingDbContext check = postgres.NewDb();
        Room room = await check.Rooms.Include(item => item.Residents).SingleAsync(item => item.Id == m.RoomId);
        Assert.Equal(guest.Id, Assert.Single(room.Residents).Id);
        Assert.True((await check.Documents.OfType<Lease>().SingleAsync(lease => lease.Id == again.Lease.Id)).IsActive);
        Assert.False((await check.Documents.OfType<Lease>().SingleAsync(lease => lease.Id == m.LeaseId)).IsActive);
    }

    // the months below: the meter reads 100 when installed, 110 on 20/11 and 130 on 5/12, so November uses 10 and December 20
    private static int Used(Invoice invoice) =>
        invoice.Items.SelectMany(item => item.MeterSegments ?? []).Sum(segment => segment.Usage);

    private async Task<Invoice> MakeAsync(Month m, int month, DateOnly? movedInOn = null) =>
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2026, month, movedInOn, None));

    private async Task<Invoice> MakeAndIssueAsync(Month m, int month, DateOnly? movedInOn = null)
    {
        await MakeAsync(m, month, movedInOn);
        return await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, month, new DateOnly(2026, 12, 5), None));
    }

    private async Task ReadAsync(Month m, int value) =>
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 5), value, None));

    private async Task VoidAsync(Month m, Invoice invoice) =>
        await RunAsync(u => u.Invoices.VoidInvoiceAsync(m.OwnerId, invoice.Number!, "wrong", None));

    [Fact]
    public async Task CreateInvoice_DraftOfAnotherPeriodWaits_RefusedUntilIssued()
    {
        Month m = await SetUpAsync();
        await MakeAsync(m, 11);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.DraftWaiting, () => MakeAsync(m, 12));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.DraftWaiting, () => ReadAsync(m, 130));
        Invoice november = await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 130);
        Invoice december = await MakeAndIssueAsync(m, 12);

        Assert.Equal((10, 20), (Used(november), Used(december)));
        await using HousingDbContext check = postgres.NewDb();
        Assert.Equal(2, await check.Invoices.CountAsync(invoice => invoice.RoomId == m.RoomId));
        Assert.False(await check.Invoices.AnyAsync(invoice => invoice.RoomId == m.RoomId && invoice.Status == InvoiceStatus.Draft));
    }

    [Fact]
    public async Task CreateInvoice_MoveInDraftIssuedFirst_NextPeriodStartsAtTheMoveInReading()
    {
        Month m = await SetUpAsync();
        await MakeAsync(m, 11, MoveInDay);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.DraftWaiting, () => MakeAsync(m, 12));
        Invoice moveIn = await MakeAndIssueAsync(m, 11, MoveInDay);
        await ReadAsync(m, 130);

        Assert.Equal((0, 20), (Used(moveIn), Used(await MakeAsync(m, 12))));
    }

    [Fact]
    public async Task CreateInvoice_VoidedMonthMadeAgain_KeepsItsClosingReading()
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 130);
        Invoice december = await MakeAndIssueAsync(m, 12);

        await VoidAsync(m, november);
        Invoice again = await MakeAndIssueAsync(m, 11);

        Assert.Equal((10, 20), (Used(again), Used(december)));
        // the month is billed again, so the next reading belongs to the next invoice, whatever its period
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 4), 190, None));
        Assert.Equal(60, Used(await MakeAsync(m, 12)));
    }

    [Fact]
    public async Task CreateInvoice_VoidedMonthWithALaterDraft_MadeAgainInOrder()
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 130);
        await MakeAsync(m, 12);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.DraftWaiting, () => VoidAsync(m, november));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 12, None));
        await VoidAsync(m, november);
        Invoice again = await MakeAndIssueAsync(m, 11);
        Invoice december = await MakeAndIssueAsync(m, 12);

        Assert.Equal((10, 20), (Used(again), Used(december)));
    }

    [Fact]
    public async Task CreateInvoice_VoidedMonthWithItsReadingCorrected_UsesTheNewReading()
    {
        Month m = await SetUpAsync();
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));
        await RunAsync(u => u.Invoices.RemoveLastReadingAsync(m.OwnerId, Room1, "ELEC", None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", MoveInDay, 115, None));

        Assert.Equal(15, Used(await MakeAsync(m, 11)));
    }

    [Fact]
    public async Task CreateInvoice_SamePeriodTwiceThenTheFirstVoided_EachKeepsItsUsage()
    {
        Month m = await SetUpAsync();
        Invoice regular = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 190, None));
        Invoice final = await MakeAndIssueAsync(m, 11);

        await VoidAsync(m, regular);

        Assert.Equal((80, 10), (Used(final), Used(await MakeAsync(m, 11))));
    }

    [Fact]
    public async Task BillArea_DraftOfAnotherPeriodWaits_ListedAndNothingSaved()
    {
        Month m = await SetUpAsync();
        await MakeAsync(m, 11);
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>> { ["P1"] = [new BillLine("ELEC", 130)] };

        WorkflowException refused = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Billing.BillAreaAsync(m.OwnerId, "AT1", 2026, 12, new DateOnly(2026, 12, 5), lines, None)));

        Assert.Equal([InvoiceException.DraftWaiting], refused.Problems.Select(problem => problem.Error));
        await using HousingDbContext check = postgres.NewDb();
        Assert.Equal(110, (await check.Meters.SingleAsync(meter => meter.Id == m.MeterId)).Readings[^1].Value);
    }

    private static string Lines(Invoice invoice) =>
        string.Join(", ", invoice.Items.SelectMany(item => item.MeterSegments ?? []).Select(segment => $"{segment.From.Value}-{segment.To.Value}"));

    private async Task ReplaceMeterAsync(Month m) =>
        await RunAsync(u => u.Invoices.ReplaceMeterAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 2), 125, 0, None));

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task CreateInvoice_VoidedMonthAfterTheMeterWasReplaced_BillsTheOldMeterOnly(bool newMeterRead, bool decemberIssued)
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        await ReplaceMeterAsync(m);
        if (newMeterRead)
        {
            await ReadAsync(m, 5);
        }

        if (decemberIssued)
        {
            await MakeAndIssueAsync(m, 12);
        }

        await VoidAsync(m, november);

        Assert.Equal("100-110", Lines(await MakeAsync(m, 11)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateInvoice_VoidedMonthWithoutUsage_StaysWithoutUsage(bool januaryIssued)
    {
        Month m = await SetUpAsync();
        await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 110);
        Invoice december = await MakeAndIssueAsync(m, 12);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 5), 130, None));
        if (januaryIssued)
        {
            await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None));
            await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2027, 1, new DateOnly(2027, 1, 5), None));
        }

        await VoidAsync(m, december);

        Assert.Equal("110-110", Lines(await MakeAsync(m, 12)));
    }

    [Fact]
    public async Task CreateInvoice_FinalAfterAVoidedMonthMadeAgainAndAReplacedMeter_BillsBothMeters()
    {
        Month m = await SetUpAsync();
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));
        await MakeAndIssueAsync(m, 11);
        await ReplaceMeterAsync(m);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 5, None));

        Assert.Equal("110-125, 0-5", string.Join(", ", Lines(await MakeAsync(m, 11)).Split(", ").OrderDescending(StringComparer.Ordinal)));
    }

    [Fact]
    public async Task CreateInvoice_RegularVoidedForAMoveIn_TheFinalStartsAtTheMark()
    {
        Month m = await SetUpAsync();
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));
        await MakeAndIssueAsync(m, 11, MoveInDay);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2026, 12, 4), 190, None));

        Assert.Equal("110-190", Lines(await MakeAsync(m, 11)));
    }

    [Fact]
    public async Task PrepareMoveOut_MonthVoidedAndNotMadeAgain_BillsUpToTheLastDay()
    {
        Month m = await SetUpAsync();
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));

        Invoice final = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, new DateOnly(2026, 12, 4), [new BillLine("ELEC", 190)], None));

        Assert.Equal("100-190", Lines(final));
    }

    [Fact]
    public async Task CreateInvoice_VoidedMonthWithTheNewMeterCorrected_BillsBothMeters()
    {
        Month m = await SetUpAsync();
        await MakeAndIssueAsync(m, 11);
        await ReplaceMeterAsync(m);
        await ReadAsync(m, 5);
        await VoidAsync(m, await MakeAndIssueAsync(m, 12));
        await RunAsync(u => u.Invoices.RemoveLastReadingAsync(m.OwnerId, Room1, "ELEC", None));
        await ReadAsync(m, 6);

        Assert.Equal("110-125, 0-6", string.Join(", ", Lines(await MakeAsync(m, 12)).Split(", ").OrderDescending(StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateInvoice_EarlierMonthVoided_RefusedUntilMadeAgain(bool decemberVoidedToo)
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 130);
        Invoice december = await MakeAndIssueAsync(m, 12);
        await VoidAsync(m, november);
        if (decemberVoidedToo)
        {
            await VoidAsync(m, december);
        }

        // December again when it was voided too, else January
        (int year, int month) = decemberVoidedToo ? (2026, 12) : (2027, 1);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 5), 170, None));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided,
            () => RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, year, month, null, None)));
        Invoice again = await MakeAndIssueAsync(m, 11);
        Invoice next = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, year, month, null, None));

        Assert.Equal(("100-110", decemberVoidedToo ? "110-130" : "130-170"), (Lines(again), Lines(next)));
    }

    [Fact]
    public async Task CreateInvoice_SecondInvoiceOfAMonthVoided_TheNextMonthTakesItsUsage()
    {
        Month m = await SetUpAsync();
        await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 130);
        // December's usage put on November by mistake; November still has its own invoice
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));

        Assert.Equal("110-130", Lines(await MakeAsync(m, 12)));
    }

    [Fact]
    public async Task CreateInvoice_VoidedMonthOfAnEarlierTenant_DoesNotHoldBackTheNewOne()
    {
        Month m = await SetUpAsync();
        DateOnly dec5 = new DateOnly(2026, 12, 5);
        await LeaveThenVoidAsync(m, await MakeAndIssueAsync(m, 11));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, new DateOnly(2026, 12, 4), "Moved out", None));
        Person next = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, next.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0922222222"), None));

        await RunAsync(u => u.Tenancy.TakeInTenantAsync(m.OwnerId, Room1, dec5, [next.Id], [], Lease(dec5), [new BillLine("ELEC", 130)], None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 12, dec5, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 5), 170, None));

        Assert.Equal("130-170", Lines(await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None))));
    }

    // the meter readings of each charge type, such as "ELEC 100-110, WATER 50-57"
    private static string LinesByType(Invoice invoice) =>
        string.Join(", ", invoice.Items.Where(item => item.MeterSegments is { Count: > 0 }).OrderBy(item => item.Name, StringComparer.Ordinal)
            .Select(item => $"{item.Name} {string.Join(" + ", item.MeterSegments!.Select(segment => $"{segment.From.Value}-{segment.To.Value}"))}"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateInvoice_VoidedMonthWithTwoMeterTypes_LeavesOutTheMeterReplacedSince(bool newMeterRead)
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "WATER", "Water", ChargeMethod.Metered, 10_000m, "m3", None));
        await RunAsync(u => u.Invoices.AddMeterAsync(m.OwnerId, Room1, "WATER", Nov1, 50, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "WATER", new DateOnly(2026, 12, 4), 57, None));
        Invoice november = await MakeAndIssueAsync(m, 11);
        // electricity was closed on 20/11, before this day; water after it
        await ReplaceMeterAsync(m);
        if (newMeterRead)
        {
            await ReadAsync(m, 5);
        }

        await VoidAsync(m, november);

        Assert.Equal("Electricity 100-110, Water 50-57", LinesByType(await MakeAsync(m, 11)));
    }

    [Fact]
    public async Task CreateInvoice_FinalDraftMadeAgain_StillBillsUpToTheLastDay()
    {
        Month m = await SetUpAsync();
        DateOnly lastDay = new DateOnly(2026, 12, 4);
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));
        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, lastDay, [new BillLine("ELEC", 190)], None));
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "LATE", 50_000m, lastDay, null, None));

        Assert.Equal("100-190", Lines(await MakeAsync(m, 11)));
    }

    [Fact]
    public async Task MoveOut_DraftWithoutTheLatestReading_RefusedAndNothingSaved()
    {
        Month m = await SetUpAsync();
        DateOnly lastDay = new DateOnly(2026, 12, 4);
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));
        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, lastDay, [new BillLine("ELEC", 190)], None));
        // the final draft removed, and the month made as an ordinary one: it stops where the voided invoice did
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 11, None));
        await MakeAsync(m, 11);

        WorkflowException refused = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, lastDay, "Moved out", null, None)));
        Assert.Equal([WorkflowException.NoFinalDraft], refused.Problems.Select(problem => problem.Error));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 11, None));
        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, lastDay, [], None));

        Assert.Equal("100-190", Lines(await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, lastDay, "Moved out", null, None))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoidInvoice_WhileADraftWaits_RefusedUntilTheDraftIsRemoved(bool finalDraft)
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        if (finalDraft)
        {
            await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, new DateOnly(2027, 1, 4), [new BillLine("ELEC", 130)], None));
        }
        else
        {
            await ReadAsync(m, 130);
            await MakeAsync(m, 12);
        }

        await Expect.RuleAsync<InvoiceException>(InvoiceException.DraftWaiting, () => VoidAsync(m, november));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 12, None));
        await VoidAsync(m, november);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided, () => MakeAsync(m, 12));
    }

    [Fact]
    public async Task CreateInvoice_EarlierMonthVoidedInARoomWithoutMeters_RefusedUntilMadeAgain()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room1, "ELEC", None));
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));

        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided, () => MakeAsync(m, 12));
        await MakeAndIssueAsync(m, 11);

        Assert.Equal(3_020_000m, (await MakeAsync(m, 12)).Total);
    }

    [Fact]
    public async Task CreateInvoice_FirstInvoiceOfAMonthVoidedTheSecondStands_TheNextMonthIsRefusedUntilMadeAgain()
    {
        Month m = await SetUpAsync();
        Invoice regular = await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 190);
        await MakeAndIssueAsync(m, 11);
        await VoidAsync(m, regular);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 4), 200, None));

        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided, () => MakeAsync(m, 12));
        Invoice again = await MakeAndIssueAsync(m, 11);

        Assert.Equal(("100-110", "190-200"), (Lines(again), Lines(await MakeAsync(m, 12))));
    }

    [Fact]
    public async Task CreateInvoice_SecondInvoiceOfAMonthVoidedAfterTheNextIsIssued_RefusedUntilMadeAgain()
    {
        Month m = await SetUpAsync();
        await MakeAndIssueAsync(m, 11);
        await ReadAsync(m, 130);
        Invoice second = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 4), 150, None));
        await MakeAndIssueAsync(m, 12);
        await VoidAsync(m, second);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 2, 4), 170, None));

        // December starts at 130, so nothing else would bill 110 to 130
        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided,
            () => RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None)));
        Assert.Equal("110-130", Lines(await MakeAndIssueAsync(m, 11)));
        Assert.Equal("150-170", Lines(await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None))));
    }

    [Fact]
    public async Task CreateInvoice_InvoiceWithTheRentVoidedAnotherStands_RefusedUntilTheRentIsBilledAgain()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room1, "ELEC", None));
        Invoice regular = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "LATE", 50_000m, new DateOnly(2026, 11, 28), null, None));
        Assert.Equal(50_000m, (await MakeAndIssueAsync(m, 11)).Total);
        await VoidAsync(m, regular);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided, () => MakeAsync(m, 12));

        Assert.Equal(3_020_000m, (await MakeAsync(m, 11)).Total);
    }

    // the tenant pays and leaves; then the payment is removed and the invoice voided, because something on it was wrong
    private async Task LeaveThenVoidAsync(Month m, Invoice invoice)
    {
        Payment paid = await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, invoice.Number!, invoice.Total, new DateOnly(2026, 12, 1), None));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        await RunAsync(u => u.Invoices.RemovePaymentAsync(m.OwnerId, invoice.Number!, paid.Id, None));
        await VoidAsync(m, invoice);
    }

    // the lease of the tenant who left ends and another one moves in on this day
    private async Task ChangeTenantAsync(Month m, DateOnly movedInOn, params BillLine[] readings)
    {
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, movedInOn.AddDays(-1), "Moved out", None));
        Person next = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.People.AddDocumentAsync(m.OwnerId, next.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0922222222"), None));
        await RunAsync(u => u.Tenancy.TakeInTenantAsync(m.OwnerId, Room1, movedInOn, [next.Id], [], Lease(movedInOn), readings, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, movedInOn.Year, movedInOn.Month, movedInOn, None));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public async Task CreateInvoice_VoidedMonthOfAnEarlierTenantInARoomWithoutMeters_DoesNotHoldBackTheNewOne(int moveInDay)
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room1, "ELEC", None));
        await LeaveThenVoidAsync(m, await MakeAndIssueAsync(m, 11));

        // the 5th is the collection day: the move-in invoice has whole charges and no meter mark, like a regular one
        await ChangeTenantAsync(m, new DateOnly(2026, 12, moveInDay));

        Assert.Equal(3_020_000m, (await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None))).Total);
    }

    [Fact]
    public async Task CreateInvoice_VoidedInvoiceOfATenantWhoLeftInTheSameMonth_DoesNotHoldBackTheNewOne()
    {
        Month m = await SetUpAsync();
        await LeaveThenVoidAsync(m, await MakeAndIssueAsync(m, 11));

        // both are billed on November: the first tenant's usage ends at 110, the new one's starts at 120
        await ChangeTenantAsync(m, new DateOnly(2026, 11, 25), new BillLine("ELEC", 120));
        await ReadAsync(m, 150);
        Assert.Equal("120-150", Lines(await MakeAsync(m, 12)));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 12, None));

        // nor does a second November invoice, the new tenant's final one, take the first tenant's usage
        Assert.Equal("120-150", Lines(await MakeAsync(m, 11)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateInvoice_MeterReplacedWhileTheRoomWasEmpty_TheNewTenantDoesNotPayForIt(bool lastInvoiceVoided)
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        if (lastInvoiceVoided)
        {
            await LeaveThenVoidAsync(m, november);
        }
        else
        {
            await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, november.Total, new DateOnly(2026, 12, 1), None));
            await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        }

        // 110 to 125 on the old meter, after the last invoice
        await ReplaceMeterAsync(m);
        await ChangeTenantAsync(m, new DateOnly(2026, 12, 5), new BillLine("ELEC", 5));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 4), 30, None));

        Assert.Equal("5-30", Lines(await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None))));
    }

    [Fact]
    public async Task CreateInvoice_EarlierTenantsMonthMadeAgainAfterTheNewOneMovedIn_StillHasTheirUsage()
    {
        Month m = await SetUpAsync();
        await LeaveThenVoidAsync(m, await MakeAndIssueAsync(m, 11));
        await ReplaceMeterAsync(m);
        await ChangeTenantAsync(m, new DateOnly(2026, 12, 5), new BillLine("ELEC", 5));

        Assert.Equal("100-110", Lines(await MakeAsync(m, 11)));
    }

    [Fact]
    public async Task CreateInvoice_MoveInInvoiceVoidedAfterTheMeterWasReplaced_MadeAgainWithTheMeterOfThatDay()
    {
        Month m = await SetUpAsync();
        Invoice arrived = await MakeAndIssueAsync(m, 11, MoveInDay);
        await ReplaceMeterAsync(m);
        await VoidAsync(m, arrived);
        await ReadAsync(m, 5);

        Assert.Equal("110-110", Lines(await MakeAndIssueAsync(m, 11, MoveInDay)));
        // December: 110 to 125 on the old meter, 0 to 5 on the new one
        Assert.Equal(20, Used(await MakeAsync(m, 12)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateInvoice_AChargeOfTheVoidedInvoiceIsOnNoOther_RefusedUntilItIsBilledAgain(bool voidTheRent)
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room1, "ELEC", None));
        Invoice rent = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "NET", "Internet", ChargeMethod.PerRoom, 100_000m, null, None));
        Invoice internet = await MakeAndIssueAsync(m, 11);
        Assert.Equal((3_020_000m, 100_000m), (rent.Total, internet.Total));
        await VoidAsync(m, voidTheRent ? rent : internet);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided, () => MakeAsync(m, 12));
        Assert.Equal(voidTheRent ? 3_020_000m : 100_000m, (await MakeAndIssueAsync(m, 11)).Total);

        Assert.Equal(3_120_000m, (await MakeAsync(m, 12)).Total);
    }

    [Fact]
    public async Task CreateInvoice_AChargeOfTheVoidedInvoiceIsNoLongerBilled_NotHeldBack()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room1, "ELEC", None));
        await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "NET", "Internet", ChargeMethod.PerRoom, 100_000m, null, None));
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));
        await RunAsync(u => u.Invoices.RemoveChargeTypeAsync(m.OwnerId, "AT1", "NET", None));

        // making November again could not bill it any more
        Assert.Equal(3_020_000m, (await MakeAsync(m, 12)).Total);
    }

    [Fact]
    public async Task CreateInvoice_VoidedMonthMadeAgainOnceNobodyLivesThere_TheNextMonthIsNotHeldBack()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, Room1, "ELEC", None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "CLEAN", "Cleaning", ChargeMethod.PerPerson, 30_000m, null, None));
        Invoice november = await MakeAndIssueAsync(m, 11);
        Assert.Equal(3_050_000m, november.Total);
        await LeaveThenVoidAsync(m, november);

        // the charge per person cannot be billed again: there is nobody to count
        Assert.Equal(3_020_000m, (await MakeAndIssueAsync(m, 11)).Total);
        Assert.Equal(3_020_000m, (await MakeAsync(m, 12)).Total);
    }

    [Fact]
    public async Task RemoveRoom_WhileADraftWaits_RefusedUntilTheDraftIsRemoved()
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, november.Total, new DateOnly(2026, 12, 4), None));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, new DateOnly(2026, 12, 4), "Moved out", None));
        await ReadAsync(m, 130);
        Invoice empty = await MakeAndIssueAsync(m, 12);
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", new DateOnly(2027, 1, 4), 140, None));
        await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, Room1, 2027, 1, null, None));
        DateOnly pulledDown = new DateOnly(2027, 1, 15);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.DraftWaiting, () => RunAsync(u => u.Rooms.RemoveRoomAsync(m.OwnerId, Room1, pulledDown, None)));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2027, 1, None));
        await RunAsync(u => u.Rooms.RemoveRoomAsync(m.OwnerId, Room1, pulledDown, None));

        // an invoice of a removed room can still be voided
        await VoidAsync(m, empty);
    }

    private static readonly DateOnly LastDay = new DateOnly(2026, 12, 4);

    private async Task<WorkflowProblem> MoveOutProblemAsync(Month m) =>
        Assert.Single((await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, LastDay, "Moved out", null, None)))).Problems);

    [Fact]
    public async Task MoveOut_OrdinaryDraftWithoutTheDeposit_RefusedUntilPrepared()
    {
        Month m = await SetUpAsync();
        await MakeAsync(m, 11);

        Assert.Equal(WorkflowException.DepositNotGivenBack, (await MoveOutProblemAsync(m)).Error);
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 11, None));
        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [], None));
        Invoice final = await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, LastDay, "Moved out", null, None));

        // rent and trash 3,020,000 + 10 kWh x 3,500 - the deposit 3,000,000
        Assert.Equal(55_000m, final.Total);
    }

    [Fact]
    public async Task PrepareMoveOut_PartOfTheDepositKept_IsAChargeOfItsOwn()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, "AT1", "REPAIR", "Repair", ChargeMethod.Manual, null, null, None));

        WorkflowException smaller = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [new BillLine("DEPOSIT", -2_500_000m)], None)));
        Assert.Equal(WorkflowException.DepositNotGivenBack, Assert.Single(smaller.Problems).Error);
        Invoice draft = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [new BillLine("REPAIR", 500_000m, "door")], None));

        Assert.Equal([-3_000_000m, 500_000m], draft.Items.Where(item => item.AddedOn is not null).Select(item => item.Amount).Order());
        Assert.Equal(555_000m, (await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, LastDay, "Moved out", null, None))).Total);
    }

    [Fact]
    public async Task MoveOut_DepositGivenBackTwiceOrCancelled_Refused()
    {
        Month m = await SetUpAsync();
        Invoice draft = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [], None));
        Charge deposit = draft.Items.Single(item => item.Amount < 0);

        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", -3_000_000m, LastDay, null, None));
        await MakeAsync(m, 11);
        Assert.Equal(WorkflowException.DepositNotGivenBack, (await MoveOutProblemAsync(m)).Error);
        Room room = await RunAsync(async u => (await u.Queries.GetRoomAsync(m.OwnerId, Room1, None)).Room);
        foreach (Charge charge in room.Tab)
        {
            await RunAsync(u => u.Rooms.CancelChargeAsync(m.OwnerId, Room1, charge.Id, "wrong", None));
        }

        Assert.Equal(WorkflowException.DepositNotGivenBack, (await MoveOutProblemAsync(m)).Error);
        Assert.Contains(room.Tab, charge => charge.Id == deposit.Id);
    }

    [Fact]
    public async Task PrepareMoveOut_FinalInvoiceIssuedByItself_TheDepositIsNotGivenBackAgain()
    {
        Month m = await SetUpAsync();
        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [], None));
        // issued with the small task by mistake, so nobody has moved out yet
        Invoice issued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 11, LastDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, issued.Number!, issued.Total, LastDay, None));

        Invoice rest = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [new BillLine("ELEC", 130)], None));
        Assert.Equal(70_000m, rest.Total);
        await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, LastDay, "Moved out", null, None));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(4)]
    public async Task PrepareMoveOut_SecondTenantOfTheRoom_GetsTheirOwnDepositBack(int leaseStartDay)
    {
        Month m = await SetUpAsync();
        DateOnly nextDay = LastDay.AddDays(1);
        DateOnly secondLastDay = new DateOnly(2027, 1, 4);
        await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [], None));
        await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, LastDay, "Moved out", null, None));
        TakenIn next = await RunAsync(u => u.Tenancy.TakeInTenantAsync(
            m.OwnerId, Room1, nextDay, [], [new Newcomer("Tenant", "C", "0922222222")], Lease(new DateOnly(2026, 12, leaseStartDay)), [new BillLine("ELEC", 110)], None));
        Invoice moveIn = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, Room1, 2026, 12, nextDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, moveIn.Number!, next.Draft.Total, nextDay, None));

        Invoice final = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, secondLastDay, [new BillLine("ELEC", 130)], None));

        Assert.Equal(70_000m - 3_000_000m, final.Total);
        Assert.Equal(0m, (await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, secondLastDay, "Moved out", null, None))).Balance);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PrepareMoveOut_DepositCorrectedOrRenewedOnAnEarlierInvoice_StillGivenBackWhole(bool renewed)
    {
        Month m = await SetUpAsync();
        DateOnly nextDay = LastDay.AddDays(1);
        DateOnly secondLastDay = new DateOnly(2027, 1, 4);
        // a deposit charged twice and put right, or the old lease's given back and the new one's charged
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", 3_000_000m, Nov1, null, None));
        if (!renewed)
        {
            await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", 3_000_000m, Nov1, null, None));
        }

        Invoice november = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, november.Total, LastDay, None));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, LastDay, "Renewed", None));
        await RunAsync(u => u.Rooms.SignLeaseAsync(m.OwnerId, Room1, [m.TenantId], Lease(nextDay), None));
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", -3_000_000m, nextDay, null, None));
        if (renewed)
        {
            await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "DEPOSIT", 3_000_000m, nextDay, null, None));
        }

        await ReadAsync(m, 130);
        Invoice december = await MakeAndIssueAsync(m, 12);
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, december.Number!, december.Total, nextDay, None));

        Invoice final = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, secondLastDay, [new BillLine("ELEC", 150)], None));

        Assert.Equal(70_000m - 3_000_000m, final.Total);
        Assert.Equal(0m, (await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, secondLastDay, "Moved out", null, None))).Balance);
    }

    [Fact]
    public async Task MoveTenantOut_VoidedMonthNotMadeAgain_TheLastOneStays()
    {
        Month m = await SetUpAsync();
        Person guest = await RunAsync(u => u.People.AddTenantAsync(m.OwnerId, "Tenant", "C", None));
        await RunAsync(u => u.Rooms.MoveInAsync(m.OwnerId, guest.Id, Room1, None));
        await VoidAsync(m, await MakeAndIssueAsync(m, 11));

        // someone who shares the room leaves as before
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, guest.Id, None));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.EarlierMonthVoided, () => RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None)));
        Invoice again = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, again.Number!, again.Total, LastDay, None));

        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
    }

    [Fact]
    public async Task MoveOut_LaterMonthBilledByMistakeAndVoided_StillAllowed()
    {
        Month m = await SetUpAsync();
        Invoice november = await MakeAndIssueAsync(m, 11);
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Number!, november.Total, LastDay, None));
        // the tenant leaves on 4/12: December is not theirs
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, Room1, "ELEC", LastDay, 130, None));
        await VoidAsync(m, await MakeAndIssueAsync(m, 12));

        Invoice final = await RunAsync(u => u.Tenancy.PrepareMoveOutAsync(m.OwnerId, Room1, LastDay, [], None));
        await RunAsync(u => u.Tenancy.MoveOutAsync(m.OwnerId, Room1, LastDay, "Moved out", null, None));

        Assert.Equal("110-130", Lines(final));
        Assert.Equal(70_000m - 3_000_000m, final.Total);
    }

    [Fact]
    public async Task CreateInvoice_MoveInDraftMadeAgainWithoutTheDay_KeepsIt()
    {
        Month m = await SetUpAsync();
        Assert.Equal(1_510_000m, (await MakeAsync(m, 11, MoveInDay)).Total);
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, Room1, "PAPERWORK", 200_000m, MoveInDay, null, None));

        Invoice again = await MakeAsync(m, 11);
        Assert.Equal((1_710_000m, "110-110", MoveInDay), (again.Total, Lines(again), again.MovedInOn));

        // once the draft is removed, the month is an ordinary one again
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, Room1, 2026, 11, None));
        Invoice ordinary = await MakeAsync(m, 11);
        Assert.Equal((3_255_000m, "100-110", (DateOnly?)null), (ordinary.Total, Lines(ordinary), ordinary.MovedInOn));
    }
}
