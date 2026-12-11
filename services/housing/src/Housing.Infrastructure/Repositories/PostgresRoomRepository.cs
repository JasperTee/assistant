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
    public async Task<IReadOnlyList<Room>> ListAllAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await WithAreaAndMeters(ownerId)
            .Include("_charges")
            .Include(room => room.Invoices).ThenInclude(invoice => invoice.Items)
            .OrderBy(room => EF.Property<Area>(room, "_area").Code).ThenBy(room => room.Code).ThenBy(room => room.Id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<Guid, string>> CodesAsync(Guid ownerId, IReadOnlyCollection<Guid> roomIds, CancellationToken cancellationToken) =>
        await db.Rooms.Of(ownerId)
            .Where(room => roomIds.Contains(room.Id))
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
        // the rooms with a meter behind this one's, whose usage its invoice takes off; and the rooms this one's meters are behind, whose
        // invoices use its readings (ADR-61)
        List<Guid> mains = room.Meters.Select(meter => meter.BehindRoomId).OfType<Guid>().Distinct().ToList();
        await db.Rooms.Include(other => other.Meters)
            .Where(other => mains.Contains(other.Id) || other.Meters.Any(meter => meter.BehindRoomId == room.Id))
            .LoadAsync(cancellationToken);
        await db.Invoices.Include(invoice => invoice.Items)
            .Where(invoice => invoice.RoomId == room.Id || mains.Contains(invoice.RoomId))
            .LoadAsync(cancellationToken);
    }

    private IQueryable<Room> WithAreaAndMeters(Guid ownerId) =>
        db.Rooms.Of(ownerId)
            .Include(room => room.Meters)
            .Include("_area.ChargeTypes");

    private IQueryable<Charge> OpenItems(Guid roomId) =>
        db.Charges.Where(item => EF.Property<Guid?>(item, "RoomId") == roomId
            && (item.Status == ChargeStatus.OnTab || item.Status == ChargeStatus.Draft));

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Room>> FindRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.Rooms.Of(ownerId)
            .Include(room => room.Invoices).ThenInclude(invoice => invoice.Items)
            .Include("_charges")
            .Include("_area")
            .Where(room => room.RemovedOn < day
                && !db.Documents.OfType<Lease>().Any(lease => lease.RoomId == room.Id && !(lease.EndedOn < day)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Charge>> FindCancelledChargesBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken)
    {
        IQueryable<Room> owned = db.Rooms.Of(ownerId);
        return await db.Charges
            .Where(item => item.Status == ChargeStatus.Cancelled && item.InvoiceId == null && item.AddedOn < day
                && owned.Any(room => room.Id == EF.Property<Guid?>(item, "RoomId")))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Meter>> ListMetersAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Rooms.Of(ownerId)
            .Where(room => room.RemovedOn == null)
            .SelectMany(room => room.Meters)
            .ToListAsync(cancellationToken);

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
    public void Remove(Charge charge) => db.Charges.Remove(charge);

    /// <inheritdoc/>
    public void Remove(Meter meter) => db.Meters.Remove(meter);
}
