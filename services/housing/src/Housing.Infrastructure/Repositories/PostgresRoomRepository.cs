namespace Housing.Infrastructure.Repositories;

/// <summary>
/// The owner's rooms in PostgreSQL. Each method loads one piece; EF Core links it to the room, its area and the other rooms already
/// loaded by the same command (ADR-23).
/// </summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresRoomRepository(HousingDbContext db) : IRoomRepository
{
    /// <inheritdoc/>
    public Task<bool> CodeInUseAsync(Guid areaId, string code, CancellationToken cancellationToken) =>
        db.Rooms.AnyAsync(room => EF.Property<Guid>(room, "AreaId") == areaId && room.Code == code && room.RemovedOn == null, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> AnyInUseAsync(Guid areaId, CancellationToken cancellationToken) =>
        db.Rooms.AnyAsync(room => EF.Property<Guid>(room, "AreaId") == areaId && room.RemovedOn == null, cancellationToken);

    /// <inheritdoc/>
    public Task<Room?> FindAsync(Guid ownerId, string areaCode, string roomCode, CancellationToken cancellationToken) =>
        WithAreaAndMeters(ownerId).SingleOrDefaultAsync(
            room => room.Code == roomCode && room.RemovedOn == null
                && EF.Property<Area>(room, "_area").Code == areaCode && EF.Property<Area>(room, "_area").RemovedOn == null,
            cancellationToken);

    /// <inheritdoc/>
    public Task<Room?> FindAsync(Guid ownerId, Guid roomId, CancellationToken cancellationToken) =>
        WithAreaAndMeters(ownerId).SingleOrDefaultAsync(room => room.Id == roomId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Room>> FindLetAsync(Guid areaId, CancellationToken cancellationToken) =>
        await db.Rooms
            .Include(room => room.Meters)
            .Include("_area.ChargeTypes")
            .Where(room => EF.Property<Guid>(room, "AreaId") == areaId && room.RemovedOn == null
                && db.Documents.OfType<Lease>().Any(lease => lease.RoomId == room.Id && lease.EndedOn == null))
            .OrderBy(room => room.Code)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Room>> ListAsync(Guid areaId, CancellationToken cancellationToken) =>
        await db.Rooms
            .Include(room => room.Meters)
            .Include(room => room.Residents)
            .Include("_area.ChargeTypes")
            .Where(room => EF.Property<Guid>(room, "AreaId") == areaId && room.RemovedOn == null)
            .OrderBy(room => room.Code)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, string>> CodesAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Rooms
            .Where(room => EF.Property<Area>(room, "_area").OwnerId == ownerId)
            .Select(room => new { room.Id, Code = EF.Property<Area>(room, "_area").Code + "_" + room.Code })
            .ToDictionaryAsync(item => item.Id, item => item.Code, cancellationToken);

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
