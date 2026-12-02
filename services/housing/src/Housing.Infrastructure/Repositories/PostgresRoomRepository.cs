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
    public Task<bool> AnyInUseAsync(Guid areaId, CancellationToken cancellationToken) =>
        db.Rooms.AnyAsync(room => EF.Property<Guid>(room, "AreaId") == areaId && room.RemovedOn == null, cancellationToken);

    /// <inheritdoc/>
    public Task<Room?> FindAsync(Guid ownerId, Guid roomId, CancellationToken cancellationToken) =>
        WithAreaAndMeters(ownerId).SingleOrDefaultAsync(room => room.Id == roomId, cancellationToken);

    /// <inheritdoc/>
    public Task<Room?> FindByMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken) =>
        WithAreaAndMeters(ownerId).SingleOrDefaultAsync(room => room.Meters.Any(meter => meter.Id == meterId), cancellationToken);

    /// <inheritdoc/>
    public Task LoadResidentsAsync(Room room, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(room);
        return db.Entry(room).Collection(item => item.Residents).LoadAsync(cancellationToken);
    }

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
    public async Task LoadForInvoiceAsync(Room room, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(room);
        await db.Entry(room).Collection(item => item.Residents).LoadAsync(cancellationToken);
        await OpenItems(room.Id).LoadAsync(cancellationToken);
        await db.Invoices.Include(invoice => invoice.Items)
            .Where(invoice => invoice.RoomId == room.Id && invoice.Status != InvoiceStatus.Voided)
            .LoadAsync(cancellationToken);
    }

    private IQueryable<Room> WithAreaAndMeters(Guid ownerId) =>
        db.Rooms
            .Include(room => room.Meters)
            .Include("_area.ChargeTypes")
            .Where(room => EF.Property<Area>(room, "_area").OwnerId == ownerId);

    private IQueryable<Charge> OpenItems(Guid roomId) =>
        db.Charges.Where(item => EF.Property<Guid?>(item, "RoomId") == roomId
            && (item.Status == ChargeStatus.OnTab || item.Status == ChargeStatus.Draft));
}
