namespace Housing.Infrastructure.Repositories;

/// <summary>Reads an owner's data from PostgreSQL without tracking it, so nothing read is ever saved (ADR-45).</summary>
/// <param name="db">The request's database context.</param>
public sealed class PostgresHousingReader(HousingDbContext db) : IHousingReader
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<Area>> ListAreasAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Areas.AsNoTracking()
            .Include(area => area.ChargeTypes)
            .Where(area => area.OwnerId == ownerId && area.RemovedOn == null)
            .OrderBy(area => area.Code)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindAreaAsync(Guid ownerId, string areaCode, CancellationToken cancellationToken) =>
        db.Areas.AsNoTrackingWithIdentityResolution()
            .Include(area => area.ChargeTypes)
            .Include(area => area.Rooms.Where(room => room.RemovedOn == null)).ThenInclude(room => room.Residents)
            .AsSplitQuery()
            .SingleOrDefaultAsync(area => area.OwnerId == ownerId && area.Code == areaCode && area.RemovedOn == null, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> FindLetRoomIdsAsync(Guid areaId, CancellationToken cancellationToken) =>
        await db.Rooms
            .Where(room => EF.Property<Guid>(room, "AreaId") == areaId
                && db.Documents.OfType<Lease>().Any(lease => lease.RoomId == room.Id && lease.EndedOn == null))
            .Select(room => room.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<Room?> FindRoomAsync(Guid ownerId, string areaCode, string roomCode, CancellationToken cancellationToken) =>
        db.Rooms.AsNoTrackingWithIdentityResolution()
            .Include("_area.ChargeTypes")
            .Include(room => room.Meters)
            .Include(room => room.Residents)
            .Include("_charges")
            .Include(room => room.Invoices.Where(invoice => invoice.Status != InvoiceStatus.Voided)).ThenInclude(invoice => invoice.Items)
            .AsSplitQuery()
            .SingleOrDefaultAsync(
                room => room.Code == roomCode && room.RemovedOn == null
                    && EF.Property<Area>(room, "_area").OwnerId == ownerId
                    && EF.Property<Area>(room, "_area").Code == areaCode
                    && EF.Property<Area>(room, "_area").RemovedOn == null,
                cancellationToken);

    /// <inheritdoc/>
    public Task<Lease?> FindLeaseInForceAsync(Guid roomId, CancellationToken cancellationToken) =>
        db.Documents.OfType<Lease>().AsNoTracking()
            .Include(lease => lease.Files)
            .SingleOrDefaultAsync(lease => lease.RoomId == roomId && lease.EndedOn == null, cancellationToken);

    /// <inheritdoc/>
    public Task<Invoice?> FindInvoiceAsync(Guid ownerId, string number, CancellationToken cancellationToken) =>
        OfOwner(ownerId).Include(invoice => invoice.Items).SingleOrDefaultAsync(invoice => invoice.Number == number, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> ListIssuedAsync(Guid ownerId, Guid? areaId, CancellationToken cancellationToken) =>
        await OfOwner(ownerId)
            .Include(invoice => invoice.Items)
            .Where(invoice => invoice.Status == InvoiceStatus.Issued
                && (areaId == null || db.Rooms.Any(room => room.Id == invoice.RoomId && EF.Property<Guid>(room, "AreaId") == areaId)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Tenant>> ListTenantsAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.People.OfType<Tenant>().AsNoTrackingWithIdentityResolution()
            .Include(tenant => tenant.Documents).ThenInclude(document => document.Files)
            .Where(tenant => EF.Property<Guid>(tenant, "OwnerId") == ownerId)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, string>> RoomCodesAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Rooms
            .Where(room => EF.Property<Area>(room, "_area").OwnerId == ownerId)
            .Select(room => new { room.Id, Code = EF.Property<Area>(room, "_area").Code + "_" + room.Code })
            .ToDictionaryAsync(item => item.Id, item => item.Code, cancellationToken);

    private IQueryable<Invoice> OfOwner(Guid ownerId) =>
        db.Invoices.AsNoTracking()
            .Where(invoice => db.Rooms.Any(room => room.Id == invoice.RoomId && EF.Property<Area>(room, "_area").OwnerId == ownerId));
}
