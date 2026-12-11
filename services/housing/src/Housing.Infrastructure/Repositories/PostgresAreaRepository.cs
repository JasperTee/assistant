namespace Housing.Infrastructure.Repositories;

/// <summary>The owner's areas in PostgreSQL, each with its charge types, never all its rooms.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresAreaRepository(HousingDbContext db) : IAreaRepository
{
    /// <inheritdoc/>
    public Task<bool> CodeInUseAsync(Guid ownerId, string code, CancellationToken cancellationToken) =>
        db.Areas.AnyAsync(area => area.OwnerId == ownerId && area.Code == code && area.RemovedOn == null, cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindAsync(Guid ownerId, string code, CancellationToken cancellationToken) =>
        WithChargeTypes(ownerId).SingleOrDefaultAsync(area => area.Code == code && area.RemovedOn == null, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Area>> ListAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await WithChargeTypes(ownerId).Where(area => area.RemovedOn == null).OrderBy(area => area.Code).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Area>> ListAllAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await WithChargeTypes(ownerId).OrderBy(area => area.Code).ThenBy(area => area.Id).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> ChargeTypeInUseAsync(Guid chargeTypeId, CancellationToken cancellationToken) =>
        await db.Meters.AnyAsync(meter => meter.ChargeTypeId == chargeTypeId, cancellationToken)
        || await db.Charges.AnyAsync(
            item => item.ChargeTypeId == chargeTypeId && (item.Status == ChargeStatus.OnTab || item.Status == ChargeStatus.Draft), cancellationToken);

    /// <inheritdoc/>
    public void Add(Area area) => db.Areas.Add(area);

    private IQueryable<Area> WithChargeTypes(Guid ownerId) =>
        db.Areas.Include(area => area.ChargeTypes).Where(area => area.OwnerId == ownerId);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Area>> FindRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken) =>
        await db.Areas
            .Include(area => area.ChargeTypes)
            .Include(area => area.Rooms)
            .Where(area => area.OwnerId == ownerId && area.RemovedOn < day)
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public void Remove(Area area) => db.Areas.Remove(area);
}
