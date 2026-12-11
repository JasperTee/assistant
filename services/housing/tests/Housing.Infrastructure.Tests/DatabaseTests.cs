using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Housing.Infrastructure.Tests;

// fake people, places and numbers only
[Collection("postgres")]
public class DatabaseTests(PostgresFixture postgres)
{
    private static readonly DateOnly Nov1 = new DateOnly(2026, 11, 1);
    private static readonly DateOnly MoveInDay = new DateOnly(2026, 11, 20); // half of the period 5/11 to 4/12

    // 23001: refused by ON DELETE RESTRICT; 23503: refused by a foreign key with no action
    private static readonly string[] Refusals = ["23001", "23503"];

    [Fact]
    public void Migrations_MatchTheModel()
    {
        using HousingDbContext db = postgres.NewDb();
        Assert.False(db.Database.HasPendingModelChanges(), "The model changed: add a migration with \"dotnet ef migrations add\".");
    }

    [Fact]
    public void Model_BuildsWithoutWarnings()
    {
        List<string> warnings = new List<string>();
        DbContextOptionsBuilder<HousingDbContext> builder = new DbContextOptionsBuilder<HousingDbContext>();
        HousingDbContext.Configure(builder, "Host=unused");
        // a fresh model, not the one the fixture already built and cached
        builder.EnableServiceProviderCaching(false).LogTo(warnings.Add, LogLevel.Warning);
        using HousingDbContext db = new HousingDbContext(builder.Options, PostgresFixture.Cipher);

        _ = db.Model;

        Assert.Empty(warnings);
    }

    // a new table fails this test until QueryWorkflow.GetEverythingAsync returns it too: the workbook shows the whole database (ADR-59)
    [Fact]
    public void Tables_AreAllInGetEverything()
    {
        using HousingDbContext db = postgres.NewDb();

        IEnumerable<string?> tables = db.Model.GetEntityTypes().Select(type => type.GetTableName()).Distinct().Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "areas", "audit_entries", "charge_types", "charges", "contact_details", "document_files", "documents", "file_locations", "identity_cards",
                "invoices", "leases", "meter_readings", "meters", "payments", "people", "person_documents", "residence_registrations", "rooms",
            ],
            tables);
    }

    [Fact]
    public async Task Save_TwoAreasWithOneCodeAtOnce_TheSecondIsAConflict()
    {
        Person owner = new Owner(Guid.CreateVersion7(), "Owner", "A", new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0900000001"));
        await using (HousingDbContext db = postgres.NewDb())
        {
            new PostgresPersonRepository(db).Add((Owner)owner);
            await db.SaveChangesAsync();
        }

        // both commands checked that "AT1" was free before either saved
        await using HousingDbContext first = postgres.NewDb();
        await using HousingDbContext second = postgres.NewDb();
        first.Areas.Add(new Area(Guid.CreateVersion7(), owner.Id, "AT1", "Area 1", "1 Test Street", 5, 7));
        second.Areas.Add(new Area(Guid.CreateVersion7(), owner.Id, "AT1", "Area 1 again", "1 Test Street", 5, 7));
        await new PostgresUnitOfWork(first).SaveAsync(CancellationToken.None);

        SaveConflictException conflict = await Assert.ThrowsAsync<SaveConflictException>(() => new PostgresUnitOfWork(second).SaveAsync(CancellationToken.None));

        Assert.IsType<DbUpdateException>(conflict.InnerException);
    }

    [Fact]
    public async Task Save_TwoInvoicesOfAnOwnerWithOneNumber_IsAConflict()
    {
        Saved saved = await SaveAMonthAsync();
        await using HousingDbContext db = postgres.NewDb();
        Invoice december = await db.Invoices.SingleAsync(invoice => invoice.Id == saved.DraftId);

        // November's invoice already has this number: counting it twice must never reach the database
        december.Issue("2026-11-001", new DateOnly(2026, 12, 5));

        await Assert.ThrowsAsync<SaveConflictException>(() => new PostgresUnitOfWork(db).SaveAsync(CancellationToken.None));
    }

    [Fact]
    public async Task RotateFieldKey_ToANewKeyAndBack_EncryptsEveryValueAgain()
    {
        Saved saved = await SaveAMonthAsync();
        FieldCipher newCipher = new FieldCipher(RandomNumberGenerator.GetBytes(32));
        int encrypted = await CountOpeningAsync(PostgresFixture.Cipher);

        // every column is found: afterwards no value opens with the old key any more
        await using (HousingDbContext db = postgres.NewDb())
        {
            Assert.Equal(encrypted, await FieldKeyRotation.RotateAsync(db, PostgresFixture.Cipher, newCipher, CancellationToken.None));
        }

        Assert.Equal((0, encrypted), (await CountOpeningAsync(PostgresFixture.Cipher), await CountOpeningAsync(newCipher)));
        await using (HousingDbContext db = postgres.NewDb())
        {
            await FieldKeyRotation.RotateAsync(db, newCipher, PostgresFixture.Cipher, CancellationToken.None);
        }

        await using HousingDbContext check = postgres.NewDb();
        Person tenant = await check.People.Include(person => person.Documents).SingleAsync(person => person.Id == saved.TenantId);
        Assert.Equal(("Tenant", "A"), (tenant.LastName, tenant.FirstName));
        Assert.Equal("000000000001", tenant.Documents.OfType<IdentityCard>().Single().Number);
        Assert.Equal("0900000001", (await check.Documents.OfType<Lease>().SingleAsync(lease => lease.Id == saved.LeaseId)).Owner.Phone);
    }

    [Fact]
    public async Task RotateFieldKey_WithTheWrongOldKey_ChangesNothing()
    {
        await SaveAMonthAsync();
        int encrypted = await CountOpeningAsync(PostgresFixture.Cipher);
        FieldCipher wrong = new FieldCipher(RandomNumberGenerator.GetBytes(32));
        await using HousingDbContext db = postgres.NewDb();

        await Assert.ThrowsAnyAsync<CryptographicException>(
            () => FieldKeyRotation.RotateAsync(db, wrong, new FieldCipher(RandomNumberGenerator.GetBytes(32)), CancellationToken.None));

        Assert.Equal(encrypted, await CountOpeningAsync(PostgresFixture.Cipher));
    }

    // how many stored byte values, in every table, open with this key; the other byte columns (prices, meter segments) never do
    private async Task<int> CountOpeningAsync(FieldCipher cipher)
    {
        await using HousingDbContext db = postgres.NewDb();
        List<string> columns = await db.Database
            .SqlQuery<string>($"SELECT format('SELECT %I FROM %I WHERE %I IS NOT NULL', column_name, table_name, column_name) AS \"Value\" FROM information_schema.columns WHERE table_schema = 'public' AND data_type = 'bytea'")
            .ToListAsync();
        int opening = 0;
        foreach (string select in columns)
        {
            // the statement comes from the database's own catalogue, quoted by format()
            string query = string.Concat("SELECT value AS \"Value\" FROM (", select, ") AS item(value)");
            foreach (byte[] value in await db.Database.SqlQueryRaw<byte[]>(query).ToListAsync())
            {
                try
                {
                    cipher.Decrypt(value);
                    opening++;
                }
                catch (Exception exception) when (exception is CryptographicException or OverflowException or ArgumentException)
                {
                }
            }
        }

        return opening;
    }

    private sealed record Saved(Guid OwnerId, Guid AreaId, Guid RoomId, Guid TenantId, Guid LeaseId, Guid MeterId, Guid DraftId, decimal DraftTotal);

    // a room let on 20/11 with its own electricity meter: an issued and part-paid move-in invoice, then a December draft with an owner's item on it
    private async Task<Saved> SaveAMonthAsync()
    {
        Person owner = new Owner(Guid.CreateVersion7(), "Owner", "A", new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0900000001"));
        Area area = new Area(Guid.CreateVersion7(), owner.Id, "AT1", "Area 1", "1 Test Street", 5, 7);
        ChargeType deposit = area.ChargeTypes.Single(type => type.Name == "Deposit");
        ChargeType penalty = area.ChargeTypes.Single(type => type.Name == "Late payment");
        Room room = area.AddRoom("P1", "Room 1");
        Room neighbour = area.AddRoom("P2", "Room 2");
        ChargeType electricity = area.AddChargeType("ELEC", "Electricity", ChargeMethod.Metered, 3_500m, "kWh");
        area.AddChargeType("TRASH", "Trash", ChargeMethod.PerRoom, 20_000m);
        Meter meter = room.AddMeter(electricity.Id, Nov1, 100);

        Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", "A");
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, "0911111111"));
        Document card = new IdentityCard(Guid.CreateVersion7(), "000000000001", "Tenant", "A", new DateOnly(1998, 3, 15), "Male", "Vietnam",
            "Test Province", "1 Test Street", new DateOnly(2021, 6, 1), new DateOnly(2038, 3, 15));
        card.AddFile(new DocumentFile(Guid.CreateVersion7(), "image/jpeg", 1_024, "fake-sha256",
            new FileLocation(LocationKind.Server, "/data/docs/card.jpg", new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero))));
        tenant.AddDocument(card);
        Person neighbourTenant = new Tenant(Guid.CreateVersion7(), "Tenant", "B");

        Document lease = new Lease(Guid.CreateVersion7(), "HD-001", Nov1,
            new LeaseParty("Owner", "A", "000000000009", "0900000001", "9 Test Street"),
            new LeaseParty("Tenant", "A", "000000000001", "0911111111", "1 Test Street", new DateOnly(1998, 3, 15)),
            Nov1, new DateOnly(2027, 10, 31), 3_000_000m, 3_000_000m);
        ((Owner)owner).SignLease(room, [(Tenant)tenant], (Lease)lease);
        ((Tenant)tenant).MoveIn(room);
        ((Tenant)neighbourTenant).MoveIn(neighbour);

        meter.Record(MoveInDay, 110);
        room.AddCharge(deposit.Id, 3_000_000m, MoveInDay);
        Invoice november = room.CreateInvoice(2026, 11, MoveInDay);
        november.Issue("2026-11-001", MoveInDay);
        november.Pay(1_000_000m, MoveInDay);
        meter.Record(new DateOnly(2026, 12, 4), 190);
        room.AddCharge(penalty.Id, 50_000m, new DateOnly(2026, 11, 28), "3 days late");
        Invoice december = room.CreateInvoice(2026, 12);

        await using HousingDbContext db = postgres.NewDb();
        db.AddRange(owner, tenant, neighbourTenant, area);
        foreach (Person person in new Person[] { owner, tenant, neighbourTenant })
        {
            db.Entry(person).Property("OwnerId").CurrentValue = owner.Id;
        }

        await db.SaveChangesAsync();
        return new Saved(owner.Id, area.Id, room.Id, tenant.Id, lease.Id, meter.Id, december.Id, december.Total);
    }

    // what CreateInvoice needs: the area's charge types, and the room with its meters, residents, open items and invoices
    private static async Task<Room> LoadForInvoiceAsync(HousingDbContext db, Guid roomId)
    {
        Room room = await db.Rooms
            .Include(item => item.Residents)
            .Include(item => item.Invoices).ThenInclude(invoice => invoice.Items)
            .Include(item => item.Meters)
            .Include("_charges")
            .SingleAsync(item => item.Id == roomId);
        Guid areaId = db.Entry(room).Property<Guid>("AreaId").CurrentValue;
        await db.Areas.Include(area => area.ChargeTypes).Where(area => area.Id == areaId).LoadAsync();
        return room;
    }

    [Fact]
    public async Task Save_AMonth_LoadsTheSameRoom()
    {
        Saved saved = await SaveAMonthAsync();

        await using HousingDbContext db = postgres.NewDb();
        Room room = await LoadForInvoiceAsync(db, saved.RoomId);

        Area area = await db.Areas.SingleAsync(item => item.Id == saved.AreaId);
        // loading an area does not add the default charge types again: four defaults, electricity and trash
        Assert.Equal(6, area.ChargeTypes.Count);
        Document lease = await db.Documents.OfType<Lease>().SingleAsync(item => item.RoomId == saved.RoomId);
        Assert.Equal(("Tenant", "A"), (((Lease)lease).Tenant.LastName, ((Lease)lease).Tenant.FirstName));
        Assert.Equal(new DateOnly(1998, 3, 15), ((Lease)lease).Tenant.BirthDate);
        Assert.Equal("A", Assert.Single(room.Residents).FirstName);
        Assert.Equal(saved.MeterId, Assert.Single(room.Meters).Id);
        Assert.Equal(3, room.Meters[0].Readings.Count);
        Assert.Equal("Late payment", Assert.Single(room.Tab).Name);
        Assert.Equal(3_510_000m, room.Owed);           // half a period of rent (1,500,000) and trash (10,000) + deposit - 1,000,000 paid
        Assert.Equal([3_000_000m, 3_000_000m], room.Prices.Values);   // the rent and the deposit from the lease
        Invoice draft = room.Invoices.Single(invoice => invoice.Id == saved.DraftId);
        Assert.Equal(saved.DraftTotal, draft.Total);
        Charge electricity = draft.Items.Single(item => item.Unit == "kWh");
        Assert.Equal(80m, electricity.Quantity);
        Assert.Equal(110, Assert.Single(electricity.MeterSegments!).From.Value);   // the reading on the move-in day
    }

    [Fact]
    public async Task CreateInvoice_AfterLoading_ReplacesTheDraftWithTheSameTotal()
    {
        Saved saved = await SaveAMonthAsync();

        await using (HousingDbContext db = postgres.NewDb())
        {
            Room room = await LoadForInvoiceAsync(db, saved.RoomId);
            Invoice draft = room.CreateInvoice(2026, 12);
            await db.SaveChangesAsync();
            Assert.Equal(saved.DraftTotal, draft.Total);
        }

        await using HousingDbContext check = postgres.NewDb();
        List<Invoice> invoices = await check.Invoices.Include(invoice => invoice.Items).Where(invoice => invoice.RoomId == saved.RoomId).ToListAsync();
        Assert.Equal(2, invoices.Count);
        Assert.DoesNotContain(invoices, invoice => invoice.Id == saved.DraftId);
        List<Charge> items = await check.Charges.Where(item => EF.Property<Guid?>(item, "RoomId") == saved.RoomId).ToListAsync();
        Assert.Equal(ChargeStatus.Issued, items.Single(item => item.Name == "Deposit").Status);
        Assert.Equal(ChargeStatus.Draft, items.Single(item => item.Name == "Late payment").Status);
        Assert.Equal(0, await check.Charges.CountAsync(item => item.InvoiceId == saved.DraftId));
    }

    [Fact]
    public async Task Save_PersonalFields_AreEncryptedInTheTable()
    {
        Saved saved = await SaveAMonthAsync();

        await using HousingDbContext db = postgres.NewDb();
        byte[] name = await db.Database.SqlQuery<byte[]>($"SELECT last_name AS \"Value\" FROM people WHERE id = {saved.TenantId}").SingleAsync();
        byte[] party = await db.Database.SqlQuery<byte[]>($"SELECT tenant_last_name AS \"Value\" FROM leases WHERE id = {saved.LeaseId}").SingleAsync();
        Person tenant = await db.People.Include(person => person.Documents).ThenInclude(document => document.Files).SingleAsync(person => person.Id == saved.TenantId);

        Assert.DoesNotContain("Tenant", Encoding.UTF8.GetString(name), StringComparison.Ordinal);
        Assert.DoesNotContain("Tenant", Encoding.UTF8.GetString(party), StringComparison.Ordinal);
        Assert.Equal(("Tenant", "A"), (tenant.LastName, tenant.FirstName));
        Assert.Equal("000000000001", tenant.Documents.OfType<IdentityCard>().Single().Number);
        Assert.Equal("/data/docs/card.jpg", tenant.Documents.OfType<IdentityCard>().Single().Files.Single().Locations.Single().Path);
        Assert.Equal(3, tenant.Documents.Count);
    }

    [Fact]
    public async Task Delete_OwnerAreaOrRoomWithData_IsRefusedByTheDatabase()
    {
        Saved saved = await SaveAMonthAsync();

        await using HousingDbContext db = postgres.NewDb();
        Func<Task>[] deletes =
        [
            () => db.Database.ExecuteSqlAsync($"DELETE FROM people WHERE id = {saved.OwnerId}"),
            () => db.Database.ExecuteSqlAsync($"DELETE FROM areas WHERE id = {saved.AreaId}"),
            () => db.Database.ExecuteSqlAsync($"DELETE FROM rooms WHERE id = {saved.RoomId}"),
        ];
        foreach (Func<Task> delete in deletes)
        {
            PostgresException refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(delete);
            Assert.Contains(refused.SqlState, Refusals);
        }
    }

    [Fact]
    public async Task Save_SecondLeaseInForceForARoom_IsRefusedByTheDatabase()
    {
        Saved saved = await SaveAMonthAsync();

        await using HousingDbContext db = postgres.NewDb();
        Room room = await db.Rooms.Include("_area.ChargeTypes").SingleAsync(item => item.Id == saved.RoomId);
        Person owner = await db.People.Include(person => person.Documents).SingleAsync(person => person.Id == saved.OwnerId);
        Person tenant = await db.People.Include(person => person.Documents).SingleAsync(person => person.Id == saved.TenantId);
        Document second = new Lease(Guid.CreateVersion7(), "L-002", Nov1,
            new LeaseParty("Owner", "A", "000000000009", "0900000001", "9 Test Street"),
            new LeaseParty("Tenant", "A", "000000000001", "0911111111", "1 Test Street"),
            Nov1, new DateOnly(2027, 10, 31), 3_000_000m, 3_000_000m);
        ((Owner)owner).SignLease(room, [(Tenant)tenant], (Lease)second);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Save_AreaOfAnOwnerWhoDoesNotExist_IsRefusedByTheDatabase()
    {
        await using HousingDbContext db = postgres.NewDb();
        db.Areas.Add(new Area(Guid.CreateVersion7(), Guid.CreateVersion7(), "AX", "Area X", "1 Test Street", 5, 7));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Save_SameRoomCodeTwiceInUse_IsRefusedByTheDatabase()
    {
        Saved saved = await SaveAMonthAsync();

        await using HousingDbContext db = postgres.NewDb();
        Area area = await db.Areas.SingleAsync(item => item.Id == saved.AreaId);
        area.AddRoom("p1", "Room 1 again");

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
