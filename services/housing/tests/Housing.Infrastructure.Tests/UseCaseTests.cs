namespace Housing.Infrastructure.Tests;

// fake people, places and numbers only; every command runs in its own context, like a real request
[Collection("postgres")]
public class UseCaseTests(PostgresFixture postgres)
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateOnly Nov1 = new DateOnly(2026, 11, 1);
    private static readonly DateOnly MoveInDay = new DateOnly(2026, 11, 20); // half of the period 5/11 to 4/12

    private sealed record Month(
        Guid OwnerId, Guid AreaId, Guid RoomId, Guid NeighbourId, Guid TenantId, Guid LeaseId, Guid MeterId, Guid DepositTypeId, Guid PenaltyTypeId);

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

    // an owner with two rooms at 3,000,000 on its own electricity meter in Room 1, a lease for Room 1, and one resident moving into each room on 20/11
    private async Task<Month> SetUpAsync()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "A", "0900000001", None));
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(owner.Id, "Tenant", "A", None));
        await RunAsync(u => u.People.AddDocumentAsync(owner.Id, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"), None));
        Person neighbour = await RunAsync(u => u.People.AddTenantAsync(owner.Id, "Tenant", "B", None));
        Area area = await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "Area 1", "1 Test Street", 5, 7, None));
        Room room = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, area.Id, "Room 1", None));
        Room room2 = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, area.Id, "Room 2", None));
        ChargeType electricity = await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, area.Id, "Electricity", ChargeMethod.Metered, 3_500m, "kWh", None));
        await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, area.Id, "Trash", ChargeMethod.PerRoom, 20_000m, null, None));
        Meter meter = await RunAsync(u => u.Invoices.AddMeterAsync(owner.Id, room.Id, electricity.Id, Nov1, 100, None));
        Document lease = await RunAsync(u => u.Rooms.SignLeaseAsync(owner.Id, room.Id, [tenant.Id], Lease(Nov1), None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(owner.Id, meter.Id, MoveInDay, 110, None));
        await RunAsync(u => u.Rooms.MoveInAsync(owner.Id, tenant.Id, room.Id, None));
        await RunAsync(u => u.Rooms.MoveInAsync(owner.Id, neighbour.Id, room2.Id, None));
        return new Month(owner.Id, area.Id, room.Id, room2.Id, tenant.Id, lease.Id, meter.Id,
            Type(area, "Deposit"), Type(area, "Late payment"));
    }

    private static Guid Type(Area area, string name) => area.ChargeTypes.Single(type => type.Name == name).Id;

    [Fact]
    public async Task MoveInThenNextPeriod_ThroughTheUseCases_BillsRentDepositFeesSharedMeterAndTab()
    {
        Month m = await SetUpAsync();

        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, m.RoomId, m.DepositTypeId, 3_000_000m, MoveInDay, null, None));
        Invoice november = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, m.RoomId, 2026, 11, MoveInDay, None));
        Invoice novemberIssued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, november.Id, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Id, 1_000_000m, MoveInDay, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, m.MeterId, new DateOnly(2026, 12, 4), 190, None));
        Charge late = await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, m.RoomId, m.PenaltyTypeId, 50_000m, new DateOnly(2026, 11, 28), "3 days late", None));
        Invoice december = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, m.RoomId, 2026, 12, null, None));
        await RunAsync(u => u.Rooms.CancelChargeAsync(m.OwnerId, m.RoomId, late.Id, "Waived", None));
        Invoice decemberIssued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, december.Id, new DateOnly(2026, 12, 5), None));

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
        Assert.Equal(23, await check.AuditEntries.CountAsync(entry => entry.OwnerId == m.OwnerId));
    }

    [Fact]
    public async Task RemoveRoom_ThroughTheUseCases_DeletesItsMetersKeepsItsInvoices()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "A", "0900000001", None));
        Area area = await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "Area 1", "1 Test Street", 5, 7, None));
        Room room = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, area.Id, "Room 5", None));
        Person tenant = await RunAsync(u => u.People.AddTenantAsync(owner.Id, "Tenant", "A", None));
        await RunAsync(u => u.People.AddDocumentAsync(owner.Id, tenant.Id, new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"), None));
        await RunAsync(u => u.Rooms.SignLeaseAsync(owner.Id, room.Id, [tenant.Id], Lease(Nov1), None));
        ChargeType electricity = await RunAsync(u => u.Invoices.AddChargeTypeAsync(owner.Id, area.Id, "Electricity", ChargeMethod.Metered, 3_500m, "kWh", None));
        Meter meter = await RunAsync(u => u.Invoices.AddMeterAsync(owner.Id, room.Id, electricity.Id, Nov1, 100, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(owner.Id, meter.Id, new DateOnly(2026, 12, 4), 150, None));
        Guid lateTypeId = area.ChargeTypes.Single(type => type.Name == "Late payment").Id;
        await RunAsync(u => u.Rooms.AddChargeAsync(owner.Id, room.Id, lateTypeId, 50_000m, Nov1, null, None));
        Invoice invoice = await RunAsync(u => u.Invoices.CreateInvoiceAsync(owner.Id, room.Id, 2026, 11, null, None));

        await RunAsync(u => u.Rooms.RemoveRoomAsync(owner.Id, room.Id, new DateOnly(2027, 1, 15), None));

        await using HousingDbContext check = postgres.NewDb();
        Room removed = await check.Rooms.SingleAsync(item => item.Id == room.Id);
        Assert.Equal(new DateOnly(2027, 1, 15), removed.RemovedOn);
        Assert.False(await check.Meters.AnyAsync(item => item.Id == meter.Id));
        Assert.Equal(0, await check.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM meter_readings WHERE meter_id = {meter.Id}").SingleAsync());
        Assert.True(await check.Invoices.AnyAsync(item => item.Id == invoice.Id));
        await Expect.RuleAsync<RoomException>(RoomException.RoomRemoved,
            () => RunAsync(u => u.Rooms.AddChargeAsync(owner.Id, room.Id, lateTypeId, 10_000m, Nov1, null, None)));
    }

    [Fact]
    public async Task RemoveBillingMistakes_ThroughTheUseCases_DeletesTheRowsKeepsIssuedCharges()
    {
        Month m = await SetUpAsync();
        ChargeType repair = await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, m.AreaId, "Repair", ChargeMethod.Manual, null, null, None));
        Charge fix = await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, m.RoomId, repair.Id, 50_000m, MoveInDay, null, None));
        Invoice november = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, m.RoomId, 2026, 11, MoveInDay, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, november.Id, MoveInDay, None));
        Payment wrong = await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, november.Id, 1_000_000m, MoveInDay, None));

        await RunAsync(u => u.Invoices.RemovePaymentAsync(m.OwnerId, november.Id, wrong.Id, None));
        await RunAsync(u => u.Invoices.RemoveChargeTypeAsync(m.OwnerId, repair.Id, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, m.MeterId, new DateOnly(2026, 12, 4), 1_900, None));
        await RunAsync(u => u.Invoices.RemoveLastReadingAsync(m.OwnerId, m.MeterId, None));
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, m.MeterId, new DateOnly(2026, 12, 4), 190, None));
        Invoice december = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, m.RoomId, 2026, 12, null, None));
        await RunAsync(u => u.Invoices.RemoveDraftAsync(m.OwnerId, december.Id, None));
        ChargeType water = await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, m.AreaId, "Water", ChargeMethod.Metered, 15_000m, "m3", None));
        Meter mistake = await RunAsync(u => u.Invoices.AddMeterAsync(m.OwnerId, m.NeighbourId, water.Id, Nov1, 0, None));
        await RunAsync(u => u.Invoices.RemoveMeterAsync(m.OwnerId, mistake.Id, None));
        ChargeType internet = await RunAsync(u => u.Invoices.AddChargeTypeAsync(m.OwnerId, m.AreaId, "Internet", ChargeMethod.PerRoom, 100_000m, null, None));
        await RunAsync(u => u.Rooms.SetRoomPriceAsync(m.OwnerId, m.RoomId, internet.Id, 80_000m, None));
        await RunAsync(u => u.Rooms.RemoveRoomPriceAsync(m.OwnerId, m.RoomId, internet.Id, None));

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
            () => RunAsync(u => u.Rooms.RemoveRoomPriceAsync(m.OwnerId, m.RoomId, m.DepositTypeId, None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.ChargeTypeInUse,
            () => RunAsync(u => u.Invoices.RemoveChargeTypeAsync(m.OwnerId, room.Meters[0].ChargeTypeId, None)));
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
        await Expect.RuleAsync<RoomException>(RoomException.AreaHasRoomsInUse, () => RunAsync(u => u.Rooms.RemoveAreaAsync(m.OwnerId, m.AreaId, Nov1, None)));
    }

    [Fact]
    public async Task RemoveOwner_NothingLeft_DeletesThemAndTheirPhone()
    {
        Person owner = await RunAsync(u => u.People.AddOwnerAsync("Owner", "C", "0900000003", None));
        Area area = await RunAsync(u => u.Rooms.AddAreaAsync(owner.Id, "Area 9", "9 Test Street", 5, 7, None));
        Room room = await RunAsync(u => u.Rooms.AddRoomAsync(owner.Id, area.Id, "Room 1", None));
        await RunAsync(u => u.Rooms.RemoveRoomAsync(owner.Id, room.Id, Nov1, None));
        await RunAsync(u => u.Rooms.RemoveAreaAsync(owner.Id, area.Id, Nov1, None));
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
            () => RunAsync(u => u.Rooms.AddChargeAsync(other.Id, m.RoomId, m.PenaltyTypeId, 100_000m, Nov1, null, None)));
        await Expect.RuleAsync<PersonException>(PersonException.PersonNotFound,
            () => RunAsync(u => u.Rooms.MoveOutAsync(other.Id, m.TenantId, None)));
        await Expect.RuleAsync<RoomException>(RoomException.LeaseNotFound,
            () => RunAsync(u => u.Rooms.EndLeaseAsync(other.Id, m.LeaseId, Nov1, "Moved out", None)));
        await Expect.RuleAsync<InvoiceException>(InvoiceException.MeterNotFound,
            () => RunAsync(u => u.Invoices.RecordReadingAsync(other.Id, m.MeterId, Nov1, 200, None)));
    }

    [Fact]
    public async Task AddRoom_SameNameDifferentCase_IsADuplicate()
    {
        Month m = await SetUpAsync();

        await Expect.RuleAsync<RoomException>(RoomException.DuplicateRoomName,
            () => RunAsync(u => u.Rooms.AddRoomAsync(m.OwnerId, m.AreaId, "ROOM 1", None)));
    }

    [Fact]
    public async Task ReplaceMeter_ThroughTheUseCases_RetiresTheOldOneInTheSameRoom()
    {
        Month m = await SetUpAsync();

        Meter replacement = await RunAsync(u => u.Invoices.ReplaceMeterAsync(m.OwnerId, m.MeterId, new DateOnly(2026, 11, 25), 140, 0, None));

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
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, m.RoomId, m.DepositTypeId, 3_000_000m, MoveInDay, null, None));
        Invoice moveIn = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, m.RoomId, 2026, 11, MoveInDay, None));
        Invoice issued = await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, moveIn.Id, MoveInDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, moveIn.Id, issued.Balance, MoveInDay, None));
        DateOnly lastDay = new DateOnly(2026, 12, 4);

        // the final invoice is the same period again: usage since the move-in, and the deposit given back as a charge
        await RunAsync(u => u.Invoices.RecordReadingAsync(m.OwnerId, m.MeterId, lastDay, 190, None));
        await RunAsync(u => u.Rooms.AddChargeAsync(m.OwnerId, m.RoomId, m.DepositTypeId, -3_000_000m, lastDay, "given back at move-out", None));
        Invoice final = await RunAsync(u => u.Invoices.CreateInvoiceAsync(m.OwnerId, m.RoomId, 2026, 11, null, None));
        await RunAsync(u => u.Invoices.IssueInvoiceAsync(m.OwnerId, final.Id, lastDay, None));
        await RunAsync(u => u.Invoices.PayAsync(m.OwnerId, final.Id, final.Total, lastDay, None));
        await RunAsync(u => u.Invoices.WriteNoteAsync(m.OwnerId, final.Id, "Deposit sent back by bank transfer", None));
        await RunAsync(u => u.Rooms.MoveOutAsync(m.OwnerId, m.TenantId, None));
        await RunAsync(u => u.Rooms.EndLeaseAsync(m.OwnerId, m.LeaseId, lastDay, "Moved out", None));

        // 80 kWh x 3,500 - 3,000,000 deposit
        Assert.Equal(-2_720_000m, final.Total);
        await using HousingDbContext check = postgres.NewDb();
        Invoice stored = await check.Invoices.Include(invoice => invoice.Items).SingleAsync(invoice => invoice.Id == final.Id);
        Assert.True(stored.IsPaid);
        Assert.Equal(-2_720_000m, stored.Payments.Single().Amount);
        Assert.Equal("Deposit sent back by bank transfer", stored.Note);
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
}
