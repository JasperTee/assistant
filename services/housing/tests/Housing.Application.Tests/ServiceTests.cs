namespace Housing.Application.Tests;

// fake people, places and numbers only; the ports are fakes, so these tests check the use cases alone
public class ServiceTests
{
    private static readonly Guid OwnerId = Guid.CreateVersion7();
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly IAreaRepository _areas = Substitute.For<IAreaRepository>();
    private readonly IRoomRepository _rooms = Substitute.For<IRoomRepository>();
    private readonly IPersonRepository _people = Substitute.For<IPersonRepository>();
    private readonly IDocumentRepository _documents = Substitute.For<IDocumentRepository>();
    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IAuditLog _auditLog = Substitute.For<IAuditLog>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    private RoomService RoomService => new(_areas, _rooms, _people, _documents, _auditLog, _unitOfWork, TimeProvider.System);

    private PersonService PersonService => new(_people, _documents, _auditLog, _unitOfWork, TimeProvider.System);

    private InvoiceService InvoiceService => new(_areas, _rooms, _invoices, _auditLog, _unitOfWork, TimeProvider.System);

    private static Area Area() => new(Guid.CreateVersion7(), OwnerId, "AT1", "Area 1", "1 Test Street", 5, 7);

    private static Owner Owner() => new(OwnerId, "Owner", "A", new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0900000001"));

    [Fact]
    public async Task AddRoom_NewCode_SavesWithOneAuditLine()
    {
        Area area = Area();
        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);

        Room room = await RoomService.AddRoomAsync(OwnerId, "at1", "p1", "Room 1", RoomKind.Room, None);

        Assert.Equal("P1", room.Code);

        Assert.Same(room, Assert.Single(area.Rooms));
        _auditLog.Received(1).Add(Arg.Is<AuditEntry>(entry =>
            entry.OwnerId == OwnerId && entry.Command == "AddRoom" && entry.TargetId == room.Id && entry.At != default));
        await _unitOfWork.Received(1).SaveAsync(None);
    }

    [Fact]
    public async Task AddRoom_CodeTaken_ThrowsAndSavesNothing()
    {
        Area area = Area();
        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);
        _rooms.CodeInUseAsync(area.Id, "P1", None).Returns(true);

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateRoomCode, () => RoomService.AddRoomAsync(OwnerId, "AT1", " p1 ", "Room 1", RoomKind.Room, None));
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddRoom_AreaOfAnotherOwner_Throws()
    {
        await Expect.RuleAsync<RoomException>(RoomException.AreaNotFound, () => RoomService.AddRoomAsync(OwnerId, "AT9", "P1", "Room 1", RoomKind.Room, None));
    }

    [Fact]
    public async Task AddArea_NewCode_StartsWithTheDefaultChargeTypes()
    {
        _people.FindOwnerAsync(OwnerId, None).Returns(Owner());

        Area area = await RoomService.AddAreaAsync(OwnerId, "AT1", "Area 1", "1 Test Street", 5, 7, None);

        Assert.Equal(["RENT", "DEPOSIT", "PAPERWORK", "LATE"], area.ChargeTypes.Select(type => type.Code));
        Assert.Equal(ChargeMethod.PerRoom, area.ChargeTypes[0].Method);
        Assert.All(area.ChargeTypes, type => Assert.Null(type.UnitPrice));
        _areas.Received(1).Add(area);
    }

    [Fact]
    public async Task AddArea_CodeTaken_Throws()
    {
        _people.FindOwnerAsync(OwnerId, None).Returns(Owner());
        _areas.CodeInUseAsync(OwnerId, "AT1", None).Returns(true);

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateAreaCode,
            () => RoomService.AddAreaAsync(OwnerId, "at1", "Area 1", "1 Test Street", 5, 7, None));
        _areas.DidNotReceive().Add(Arg.Any<Area>());
    }

    [Fact]
    public async Task AddArea_UnknownOwner_Throws()
    {
        await Expect.RuleAsync<PersonException>(PersonException.PersonNotFound,
            () => RoomService.AddAreaAsync(OwnerId, "AT1", "Area 1", "1 Test Street", 5, 7, None));
    }

    private static Lease Lease(DateOnly startOn) => new Lease(Guid.CreateVersion7(), "L-001", startOn,
        new LeaseParty("Owner", "A", "000000000009", "0900000001", "9 Test Street"),
        new LeaseParty("Tenant", "A", "000000000001", "0911111111", "1 Test Street"),
        startOn, startOn.AddYears(1).AddDays(-1), 3_000_000m, 3_000_000m);

    // a tenant of the owner with a phone, found by the fake repository
    private Guid Tenant()
    {
        Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", "A");
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"));
        _people.FindTenantAsync(OwnerId, tenant.Id, None).Returns((Tenant)tenant);
        return tenant.Id;
    }

    [Fact]
    public async Task SignLease_RoomHasALeaseInForce_ThrowsAndSavesNothing()
    {
        Room room = Area().AddRoom("P1", "Room 1");
        _people.FindOwnerAsync(OwnerId, None).Returns(Owner());
        _rooms.FindAsync(OwnerId, "AT1", "P1", None).Returns(room);
        _documents.FindLastLeaseAsync(room.Id, None).Returns(Lease(new DateOnly(2026, 1, 1)));

        Guid tenantId = Tenant();

        await Expect.RuleAsync<RoomException>(RoomException.RoomAlreadyLet,
            () => RoomService.SignLeaseAsync(OwnerId, "AT1_P1", [tenantId], Lease(new DateOnly(2026, 7, 1)), None));
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignLease_StartsBeforeTheLastLeaseEnded_Throws()
    {
        Room room = Area().AddRoom("P1", "Room 1");
        Document last = Lease(new DateOnly(2026, 1, 1));
        ((Lease)last).End(new DateOnly(2026, 6, 30), "Moved out");
        _people.FindOwnerAsync(OwnerId, None).Returns(Owner());
        _rooms.FindAsync(OwnerId, "AT1", "P1", None).Returns(room);
        _documents.FindLastLeaseAsync(room.Id, None).Returns((Lease)last);

        Guid tenantId = Tenant();

        await Expect.RuleAsync<RoomException>(RoomException.LeaseStartsBeforeLastEnded,
            () => RoomService.SignLeaseAsync(OwnerId, "AT1_P1", [tenantId], Lease(new DateOnly(2026, 6, 1)), None));
    }

    [Fact]
    public async Task RemoveRoom_RoomOfAnotherOwner_ThrowsAndLoadsNothingMore()
    {
        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound,
            () => RoomService.RemoveRoomAsync(OwnerId, "AT1_P9", new DateOnly(2027, 1, 15), None));
        await _rooms.DidNotReceive().LoadResidentsAsync(Arg.Any<Room>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MoveOut_TenantLivesNowhere_Throws()
    {
        Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", "A");
        _people.FindTenantAsync(OwnerId, tenant.Id, None).Returns((Tenant)tenant);

        await Expect.RuleAsync<RoomException>(RoomException.ResidentNotFound, () => RoomService.MoveOutAsync(OwnerId, tenant.Id, None));
    }

    [Fact]
    public async Task CreateInvoice_RoomOfAnotherOwner_ThrowsAndLoadsNothingMore()
    {
        await Expect.RuleAsync<RoomException>(RoomException.RoomNotFound,
            () => InvoiceService.CreateInvoiceAsync(OwnerId, "AT1_P9", 2026, 11, movedInOn: null, None));
        await _rooms.DidNotReceive().LoadForInvoiceAsync(Arg.Any<Room>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueInvoice_TwoAlreadyNumbered_GetsTheThirdNumberOfItsMonth()
    {
        Area area = Area();
        Room room = area.AddRoom("P1", "Room 1");
        Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", "A");
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"));
        Owner().SignLease(room, [(Tenant)tenant], Lease(new DateOnly(2026, 11, 5)));
        room.CreateInvoice(2026, 11);
        _rooms.FindAsync(OwnerId, "AT1", "P1", None).Returns(room);
        _invoices.CountNumberedAsync(OwnerId, 2026, 11, None).Returns(2);

        Invoice issued = await InvoiceService.IssueInvoiceAsync(OwnerId, "AT1_P1", 2026, 11, new DateOnly(2026, 11, 5), None);

        Assert.Equal("2026-11-003", issued.Number);
        Assert.Equal(InvoiceStatus.Issued, issued.Status);
    }

    [Fact]
    public async Task IssueArea_TwoDrafts_NumbersThemAfterTheMonthsLastAndSavesOnce()
    {
        Area area = Area();
        List<Invoice> drafts = new List<Invoice>();
        Dictionary<Guid, string> codes = new Dictionary<Guid, string>();
        foreach (string code in new[] { "P1", "P2" })
        {
            Room room = area.AddRoom(code, $"Room {code}");
            codes[room.Id] = $"AT1_{code}";
            Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", code);
            tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"));
            Owner().SignLease(room, [(Tenant)tenant], Lease(new DateOnly(2026, 11, 5)));
            drafts.Add(room.CreateInvoice(2026, 11));
        }

        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);
        _invoices.FindDraftsAsync(area.Id, 2026, 11, None).Returns(drafts);
        _invoices.CountNumberedAsync(OwnerId, 2026, 11, None).Returns(4);
        _rooms.CodesAsync(OwnerId, Arg.Any<IReadOnlyCollection<Guid>>(), None).Returns(codes);
        BillingWorkflow billing = new BillingWorkflow(_areas, _rooms, _invoices, _auditLog, _unitOfWork, TimeProvider.System);

        IReadOnlyList<RoomInvoice> issued = await billing.IssueAreaAsync(OwnerId, "AT1", 2026, 11, new DateOnly(2026, 11, 5), None);

        Assert.Equal(["AT1_P1 2026-11-005", "AT1_P2 2026-11-006"], issued.Select(line => $"{line.RoomCode} {line.Invoice.Number}"));
        _auditLog.Received(2).Add(Arg.Is<AuditEntry>(entry => entry.Command == "IssueArea"));
        await _unitOfWork.Received(1).SaveAsync(None);
    }

    [Fact]
    public async Task BillArea_LetRoom_LoadsItOnceAndMakesItsDraft()
    {
        Area area = Area();
        Room room = area.AddRoom("P1", "Room 1");
        Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", "A");
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"));
        Owner().SignLease(room, [(Tenant)tenant], Lease(new DateOnly(2026, 11, 5)));
        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);
        _rooms.FindLetAsync(area.Id, None).Returns([room]);
        _rooms.FindAsync(OwnerId, "AT1", "P1", None).Returns(room);
        BillingWorkflow billing = new BillingWorkflow(_areas, _rooms, _invoices, _auditLog, _unitOfWork, TimeProvider.System);
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>> { ["P1"] = [] };

        AreaBill bill = await billing.BillAreaAsync(OwnerId, "AT1", 2026, 11, new DateOnly(2026, 11, 5), lines, None);

        Assert.Equal(InvoiceStatus.Draft, Assert.Single(bill.Drafts, pair => pair.Key == "AT1_P1").Value.Status);
        await _rooms.Received(1).LoadForInvoiceAsync(room, None);
        await _unitOfWork.Received(1).SaveAsync(None);
    }

    [Fact]
    public async Task BillArea_RoomOfAnotherArea_ThrowsWithTheProblemAndSavesNothing()
    {
        _areas.FindAsync(OwnerId, "AT1", None).Returns(Area());
        _rooms.FindLetAsync(Arg.Any<Guid>(), None).Returns([]);
        BillingWorkflow billing = new BillingWorkflow(_areas, _rooms, _invoices, _auditLog, _unitOfWork, TimeProvider.System);
        Dictionary<string, IReadOnlyList<BillLine>> lines = new Dictionary<string, IReadOnlyList<BillLine>> { ["P7"] = [new BillLine("ELEC", 10)] };

        WorkflowException failed = await Expect.RuleAsync<WorkflowException>(WorkflowException.NothingDone,
            () => billing.BillAreaAsync(OwnerId, "AT1", 2026, 11, new DateOnly(2026, 11, 5), lines, None));

        Assert.Equal(("AT1_P7", RoomException.RoomNotFound), (failed.Problems.Single().Where, failed.Problems.Single().Error));
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Pay_UnknownInvoice_Throws()
    {
        await Expect.RuleAsync<InvoiceException>(InvoiceException.InvoiceNotFound,
            () => InvoiceService.PayAsync(OwnerId, "2026-11-009", 1_000m, new DateOnly(2026, 11, 8), None));
    }

    [Fact]
    public async Task RecordReading_RoomWithoutAMeterForTheType_Throws()
    {
        Area area = Area();
        area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        _rooms.FindAsync(OwnerId, "AT1", "P1", None).Returns(area.AddRoom("P1", "Room 1"));

        await Expect.RuleAsync<InvoiceException>(InvoiceException.MeterNotFound,
            () => InvoiceService.RecordReadingAsync(OwnerId, "AT1_P1", "ELEC", new DateOnly(2026, 11, 5), 100, None));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.ChargeTypeNotFound,
            () => InvoiceService.RecordReadingAsync(OwnerId, "AT1_P1", "GAS", new DateOnly(2026, 11, 5), 100, None));
    }

    [Fact]
    public async Task ChangeRoomCode_TakenByAnotherRoomInUse_ThrowsAndSavesNothing()
    {
        Area area = Area();
        Room room = area.AddRoom("P1", "Room 1");
        _rooms.FindAsync(OwnerId, "AT1", "P1", None).Returns(room);
        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);
        _rooms.CodeInUseAsync(area.Id, "P2", None).Returns(true);

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateRoomCode, () => RoomService.ChangeRoomCodeAsync(OwnerId, "AT1_P1", "P2", None));
        Assert.Equal("P1", room.Code);
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rename_PersonOfAnotherOwner_ThrowsAndSavesNothing()
    {
        await Expect.RuleAsync<PersonException>(PersonException.PersonNotFound,
            () => PersonService.RenameAsync(OwnerId, Guid.CreateVersion7(), "Tenant", "B", None));
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddDocument_Lease_ThrowsBecauseALeaseIsSigned()
    {
        Document lease = new Lease(Guid.CreateVersion7(), "HD-001", new DateOnly(2026, 11, 1),
            new LeaseParty("Owner", "A", "000000000009", "0900000001", "9 Test Street"),
            new LeaseParty("Tenant", "A", "000000000001", "0911111111", "1 Test Street"),
            new DateOnly(2026, 11, 1), new DateOnly(2027, 10, 31), 3_000_000m, 3_000_000m);

        await Assert.ThrowsAsync<ArgumentException>(() => PersonService.AddDocumentAsync(OwnerId, OwnerId, lease, None));
    }

    [Fact]
    public async Task AddFileLocation_UnknownFile_Throws()
    {
        Document contact = new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111");
        _documents.FindAsync<Document>(OwnerId, contact.Id, None).Returns(contact);

        await Expect.RuleAsync<PersonException>(PersonException.FileNotFound, () => PersonService.AddFileLocationAsync(
            OwnerId, contact.Id, Guid.CreateVersion7(), new FileLocation(LocationKind.Backup, "/backup/a.jpg", DateTimeOffset.UtcNow), None));
    }

    [Fact]
    public async Task RemoveChargeType_InUseInTheDatabase_ThrowsAndSavesNothing()
    {
        Area area = Area();
        Guid internetId = area.AddChargeType("NET", "Internet", ChargeMethod.PerRoom, 100_000m).Id;
        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);
        _areas.ChargeTypeInUseAsync(internetId, None).Returns(true);

        await Expect.RuleAsync<InvoiceException>(InvoiceException.ChargeTypeInUse, () => InvoiceService.RemoveChargeTypeAsync(OwnerId, "AT1", "net", None));
        Assert.Contains(area.ChargeTypes, type => type.Id == internetId);
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveArea_ARoomStillInUseInTheDatabase_Throws()
    {
        Area area = Area();
        _areas.FindAsync(OwnerId, "AT1", None).Returns(area);
        _rooms.AnyInUseAsync(area.Id, None).Returns(true);

        await Expect.RuleAsync<RoomException>(RoomException.AreaHasRoomsInUse, () => RoomService.RemoveAreaAsync(OwnerId, "AT1", new DateOnly(2027, 1, 15), None));
        Assert.Null(area.RemovedOn);
    }

    [Fact]
    public async Task RemoveOwner_WithAreasOrTenants_ThrowsAndDeletesNothing()
    {
        Person owner = Owner();
        _people.FindAsync(OwnerId, OwnerId, None).Returns(owner);
        _people.HasAreasOrTenantsAsync(OwnerId, None).Returns(true);

        await Expect.RuleAsync<PersonException>(PersonException.OwnerHasData, () => PersonService.RemoveOwnerAsync(OwnerId, None));
        _people.DidNotReceive().Remove(Arg.Any<Person>());
    }

    [Fact]
    public async Task RemoveDocument_KeptByNobodyOfTheOwner_Throws()
    {
        _people.FindHoldersAsync(OwnerId, Arg.Any<Guid>(), None).Returns([]);

        await Expect.RuleAsync<PersonException>(PersonException.DocumentNotFound, () => PersonService.RemoveDocumentAsync(OwnerId, Guid.CreateVersion7(), None));
        _documents.DidNotReceive().Remove(Arg.Any<Document>());
    }
}
