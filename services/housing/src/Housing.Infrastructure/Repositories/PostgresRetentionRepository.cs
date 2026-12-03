namespace Housing.Infrastructure.Repositories;

/// <summary>The owner's data older than the two years it is kept, in PostgreSQL (ADR-43).</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresRetentionRepository(HousingDbContext db) : IRetentionRepository
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> FindInvoicesEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken)
    {
        // a period starting in the cut-off month or later cannot have ended before it; the rest is worked out with each area's collection day
        List<Period> candidates = await (
            from invoice in db.Invoices
            join room in db.Rooms on invoice.RoomId equals room.Id
            where EF.Property<Area>(room, "_area").OwnerId == ownerId
                && invoice.Status != InvoiceStatus.Draft
                && (invoice.Year < day.Year || (invoice.Year == day.Year && invoice.Month <= day.Month))
            select new Period(invoice.Id, invoice.Year, invoice.Month, EF.Property<Area>(room, "_area").CollectionDay))
            .ToListAsync(cancellationToken);
        List<Guid> ended = candidates
            .Where(item => new DateOnly(item.Year, item.Month, item.CollectionDay).AddMonths(1).AddDays(-1) < day)
            .Select(item => item.Id)
            .ToList();
        return await db.Invoices.Include(invoice => invoice.Items).Where(invoice => ended.Contains(invoice.Id)).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Charge>> FindCancelledChargesBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.Charges
            .Where(item => item.Status == ChargeStatus.Cancelled && item.InvoiceId == null && item.AddedOn < day
                && db.Rooms.Any(room => room.Id == EF.Property<Guid?>(item, "RoomId") && EF.Property<Area>(room, "_area").OwnerId == ownerId))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Meter>> FindMetersAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Rooms
            .Where(room => EF.Property<Area>(room, "_area").OwnerId == ownerId && room.RemovedOn == null)
            .SelectMany(room => room.Meters)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Lease>> FindLeasesEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.Documents.OfType<Lease>()
            .Include(lease => lease.Files)
            .Where(lease => lease.EndedOn < day
                && db.Rooms.Any(room => room.Id == lease.RoomId && EF.Property<Area>(room, "_area").OwnerId == ownerId))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Tenant>> FindTenantsGoneBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.People.OfType<Tenant>()
            .Include(tenant => tenant.Documents).ThenInclude(document => document.Files)
            .Where(tenant => EF.Property<Guid>(tenant, "OwnerId") == ownerId && tenant.RoomId == null
                && tenant.Documents.OfType<Lease>().Any()
                && tenant.Documents.OfType<Lease>().All(lease => lease.EndedOn < day))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Room>> FindRoomsRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.Rooms
            .Include(room => room.Invoices).ThenInclude(invoice => invoice.Items)
            .Include("_charges")
            .Include("_area")
            .Where(room => EF.Property<Area>(room, "_area").OwnerId == ownerId && room.RemovedOn < day
                && !db.Documents.OfType<Lease>().Any(lease => lease.RoomId == room.Id && !(lease.EndedOn < day)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Area>> FindAreasRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.Areas
            .Include(area => area.ChargeTypes)
            .Include(area => area.Rooms)
            .Where(area => area.OwnerId == ownerId && area.RemovedOn < day)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditEntry>> FindAuditBeforeAsync(Guid ownerId, DateTimeOffset at, CancellationToken cancellationToken) =>
        await db.AuditEntries.Where(entry => entry.OwnerId == ownerId && entry.At < at).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public void Remove(Invoice invoice) => db.Invoices.Remove(invoice);

    /// <inheritdoc/>
    public void Remove(Charge charge) => db.Charges.Remove(charge);

    /// <inheritdoc/>
    public void Remove(Meter meter) => db.Meters.Remove(meter);

    /// <inheritdoc/>
    public void Remove(Document document) => db.Documents.Remove(document);

    /// <inheritdoc/>
    public void Remove(Tenant tenant) => db.People.Remove(tenant);

    /// <inheritdoc/>
    public void Remove(Room room)
    {
        ArgumentNullException.ThrowIfNull(room);
        foreach (Charge charge in db.Entry(room).Collection<Charge>("_charges").CurrentValue ?? [])
        {
            db.Charges.Remove(charge);
        }

        foreach (Invoice invoice in room.Invoices)
        {
            db.Invoices.Remove(invoice);
        }

        db.Rooms.Remove(room);
    }

    /// <inheritdoc/>
    public void Remove(Area area) => db.Areas.Remove(area);

    /// <inheritdoc/>
    public void Remove(AuditEntry entry) => db.AuditEntries.Remove(entry);

    // an invoice's period, with the collection day of its area
    private sealed record Period(Guid Id, int Year, int Month, int CollectionDay);
}
