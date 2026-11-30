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

    private static Area Area() => new(Guid.CreateVersion7(), OwnerId, "Area 1", "1 Test Street", 5, 7, FirstInvoice.IssueAtOnce);

    private static Owner Owner() => new(OwnerId, "Owner A", new ContactDetail(Guid.CreateVersion7(), "0900000001"));

    [Fact]
    public async Task AddRoom_NewName_SavesWithOneAuditLine()
    {
        var area = Area();
        _areas.FindAsync(OwnerId, area.Id, None).Returns(area);

        var room = await RoomService.AddRoomAsync(OwnerId, area.Id, "Room 1", None);

        Assert.Same(room, Assert.Single(area.Rooms));
        _auditLog.Received(1).Add(Arg.Is<AuditEntry>(entry =>
            entry.OwnerId == OwnerId && entry.Command == "AddRoom" && entry.TargetId == room.Id && entry.At != default));
        await _unitOfWork.Received(1).SaveAsync(None);
    }

    [Fact]
    public async Task AddRoom_NameTaken_ThrowsAndSavesNothing()
    {
        var area = Area();
        _areas.FindAsync(OwnerId, area.Id, None).Returns(area);
        _rooms.NameExistsAsync(area.Id, "Room 1", None).Returns(true);

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateRoomName, () => RoomService.AddRoomAsync(OwnerId, area.Id, " Room 1 ", None));
        await _unitOfWork.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddRoom_AreaOfAnotherOwner_Throws()
    {
        await Expect.RuleAsync<RoomException>(RoomException.AreaNotFound, () => RoomService.AddRoomAsync(OwnerId, Guid.CreateVersion7(), "Room 1", None));
    }

    [Fact]
    public async Task AddArea_NameTaken_Throws()
    {
        _people.FindOwnerAsync(OwnerId, None).Returns(Owner());
        _areas.NameExistsAsync(OwnerId, "Area 1", None).Returns(true);

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateAreaName,
            () => RoomService.AddAreaAsync(OwnerId, "Area 1", "1 Test Street", 5, 7, FirstInvoice.IssueAtOnce, None));
        _areas.DidNotReceive().Add(Arg.Any<Area>());
    }

    [Fact]
    public async Task AddArea_UnknownOwner_Throws()
    {
        await Expect.RuleAsync<PersonException>(PersonException.PersonNotFound,
            () => RoomService.AddAreaAsync(OwnerId, "Area 1", "1 Test Street", 5, 7, FirstInvoice.IssueAtOnce, None));
    }

    [Fact]
    public async Task MoveOut_TenantLivesNowhere_Throws()
    {
        var tenant = new Tenant(Guid.CreateVersion7(), "Tenant A");
        _people.FindTenantAsync(OwnerId, tenant.Id, None).Returns(tenant);

        await Expect.RuleAsync<RoomException>(RoomException.ResidentNotFound, () => RoomService.MoveOutAsync(OwnerId, tenant.Id, None));
    }

    [Fact]
    public async Task CreateInvoice_RoomNeverLet_Throws()
    {
        var room = Area().AddRoom("Room 1");
        _rooms.FindAsync(OwnerId, room.Id, None).Returns(room);

        await Expect.RuleAsync<RoomException>(RoomException.RoomNeverLet, () => InvoiceService.CreateInvoiceAsync(OwnerId, room.Id, 2026, 11, None));
        await _rooms.DidNotReceive().LoadForInvoiceAsync(Arg.Any<Room>(), Arg.Any<Lease>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueInvoice_TwoAlreadyNumbered_GetsTheThirdNumberOfItsMonth()
    {
        var room = Area().AddRoom("Room 1");
        var lease = new Lease(Guid.CreateVersion7(), "HD-001", new DateOnly(2026, 11, 1),
            new LeaseParty("Owner A", "000000000009", "0900000001", "9 Test Street"),
            new LeaseParty("Tenant A", "000000000001", "0911111111", "1 Test Street"),
            "Room 1", new DateOnly(2026, 11, 1), new DateOnly(2027, 10, 31), 3_000_000m, 3_000_000m);
        var tenant = new Tenant(Guid.CreateVersion7(), "Tenant A");
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), "0911111111"));
        Owner().SignLease(room, [tenant], lease);
        var draft = room.CreateInvoice(lease, 2026, 11);
        _invoices.FindAsync(OwnerId, draft.Id, None).Returns(draft);
        _invoices.CountNumberedAsync(OwnerId, 2026, 11, None).Returns(2);

        var issued = await InvoiceService.IssueInvoiceAsync(OwnerId, draft.Id, new DateOnly(2026, 11, 5), None);

        Assert.Equal("2026-11-003", issued.Number);
        Assert.Equal(InvoiceStatus.Issued, issued.Status);
    }

    [Fact]
    public async Task Pay_UnknownInvoice_Throws()
    {
        await Expect.RuleAsync<InvoiceException>(InvoiceException.InvoiceNotFound,
            () => InvoiceService.PayAsync(OwnerId, Guid.CreateVersion7(), 1_000m, new DateOnly(2026, 11, 8), fromDeposit: false, None));
    }

    [Fact]
    public async Task AddDocument_Lease_ThrowsBecauseALeaseIsSigned()
    {
        var lease = new Lease(Guid.CreateVersion7(), "HD-001", new DateOnly(2026, 11, 1),
            new LeaseParty("Owner A", "000000000009", "0900000001", "9 Test Street"),
            new LeaseParty("Tenant A", "000000000001", "0911111111", "1 Test Street"),
            "Room 1", new DateOnly(2026, 11, 1), new DateOnly(2027, 10, 31), 3_000_000m, 3_000_000m);

        await Assert.ThrowsAsync<ArgumentException>(() => PersonService.AddDocumentAsync(OwnerId, OwnerId, lease, None));
    }

    [Fact]
    public async Task AddFileLocation_UnknownFile_Throws()
    {
        var contact = new ContactDetail(Guid.CreateVersion7(), "0911111111");
        _documents.FindAsync<Document>(OwnerId, contact.Id, None).Returns(contact);

        await Expect.RuleAsync<PersonException>(PersonException.FileNotFound, () => PersonService.AddFileLocationAsync(
            OwnerId, contact.Id, Guid.CreateVersion7(), new FileLocation(LocationKind.Backup, "/backup/a.jpg", DateTimeOffset.UtcNow), None));
    }
}
