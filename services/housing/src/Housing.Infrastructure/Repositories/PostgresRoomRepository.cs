namespace Housing.Infrastructure.Repositories;

/// <summary>
/// The owner's rooms in PostgreSQL. Each method loads one piece; EF Core links it to the room, its area and the other rooms already
/// loaded by the same command (ADR-23).
/// </summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresRoomRepository(HousingDbContext db) : IRoomRepository
{
    /// <inheritdoc/>
    public Task<bool> NameExistsAsync(Guid areaId, string name, CancellationToken cancellationToken) =>
        db.Rooms.AnyAsync(room => EF.Property<Guid>(room, "AreaId") == areaId && room.Name == name, cancellationToken);

    /// <inheritdoc/>
    public Task<Room?> FindAsync(Guid ownerId, Guid roomId, CancellationToken cancellationToken) =>
        db.Rooms
            .Include(room => room.Leases)
            .Include("_area.Fees")
            .Include("_area.Meters")
            .SingleOrDefaultAsync(room => room.Id == roomId && EF.Property<Area>(room, "_area").OwnerId == ownerId, cancellationToken);

    /// <inheritdoc/>
    public async Task LoadTabAsync(Room room, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(room);
        await OpenItems(room.Id).LoadAsync(cancellationToken);
        await db.Invoices.Include(invoice => invoice.Items)
            .Where(invoice => invoice.RoomId == room.Id && invoice.Status == InvoiceStatus.Draft)
            .LoadAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task LoadForInvoiceAsync(Room room, Lease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(lease);
        await db.Entry(room).Collection(item => item.Residents).LoadAsync(cancellationToken);
        await OpenItems(room.Id).LoadAsync(cancellationToken);
        await db.Invoices.Include(invoice => invoice.Items)
            .Where(invoice => invoice.RoomId == room.Id && invoice.LeaseId == lease.Id && invoice.Status != InvoiceStatus.Voided)
            .LoadAsync(cancellationToken);

        // a shared meter is split by the rooms on it (and their residents, for ByResidents)
        var meterIds = db.Entry(room).Property<List<Guid>>("_meterIds").CurrentValue;
        await db.Rooms.Include(item => item.Residents)
            .Where(item => item.Id != room.Id && EF.Property<List<Guid>>(item, "_meterIds").Any(id => meterIds.Contains(id)))
            .LoadAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public Task LoadUsingMeterAsync(Area area, Guid meterId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(area);
        return db.Rooms
            .Where(room => EF.Property<Guid>(room, "AreaId") == area.Id && EF.Property<List<Guid>>(room, "_meterIds").Contains(meterId))
            .LoadAsync(cancellationToken);
    }

    private IQueryable<ChargeItem> OpenItems(Guid roomId) =>
        db.ChargeItems.Where(item => EF.Property<Guid?>(item, "RoomId") == roomId
            && (item.Status == ChargeItemStatus.OnTab || item.Status == ChargeItemStatus.Draft));
}
