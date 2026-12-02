namespace Housing.Infrastructure.Repositories;

/// <summary>The owner's areas in PostgreSQL, each with its charge types, never all its rooms.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresAreaRepository(HousingDbContext db) : IAreaRepository
{
    /// <inheritdoc/>
    public Task<bool> NameExistsAsync(Guid ownerId, string name, CancellationToken cancellationToken) =>
        db.Areas.AnyAsync(area => area.OwnerId == ownerId && area.Name == name, cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindAsync(Guid ownerId, Guid areaId, CancellationToken cancellationToken) =>
        WithChargeTypes(ownerId).SingleOrDefaultAsync(area => area.Id == areaId, cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindByChargeTypeAsync(Guid ownerId, Guid chargeTypeId, CancellationToken cancellationToken) =>
        WithChargeTypes(ownerId).SingleOrDefaultAsync(area => area.ChargeTypes.Any(type => type.Id == chargeTypeId), cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> ChargeTypeInUseAsync(Guid chargeTypeId, CancellationToken cancellationToken) =>
        await db.Meters.AnyAsync(meter => meter.ChargeTypeId == chargeTypeId, cancellationToken)
        || await db.Charges.AnyAsync(
            item => item.ChargeTypeId == chargeTypeId && (item.Status == ChargeStatus.OnTab || item.Status == ChargeStatus.Draft), cancellationToken);

    /// <inheritdoc/>
    public void Add(Area area) => db.Areas.Add(area);

    private IQueryable<Area> WithChargeTypes(Guid ownerId) =>
        db.Areas.Include(area => area.ChargeTypes).Where(area => area.OwnerId == ownerId);
}
