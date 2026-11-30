namespace Housing.Infrastructure.Repositories;

/// <summary>The owner's areas in PostgreSQL, each with its charge types and meters (readings included), never all its rooms.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresAreaRepository(HousingDbContext db) : IAreaRepository
{
    /// <inheritdoc/>
    public Task<bool> NameExistsAsync(Guid ownerId, string name, CancellationToken cancellationToken) =>
        db.Areas.AnyAsync(area => area.OwnerId == ownerId && area.Name == name, cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindAsync(Guid ownerId, Guid areaId, CancellationToken cancellationToken) =>
        WithChargeTypesAndMeters(ownerId).SingleOrDefaultAsync(area => area.Id == areaId, cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindByChargeTypeAsync(Guid ownerId, Guid chargeTypeId, CancellationToken cancellationToken) =>
        WithChargeTypesAndMeters(ownerId).SingleOrDefaultAsync(area => area.ChargeTypes.Any(type => type.Id == chargeTypeId), cancellationToken);

    /// <inheritdoc/>
    public Task<Area?> FindByMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken) =>
        WithChargeTypesAndMeters(ownerId).SingleOrDefaultAsync(area => area.Meters.Any(meter => meter.Id == meterId), cancellationToken);

    /// <inheritdoc/>
    public void Add(Area area) => db.Areas.Add(area);

    private IQueryable<Area> WithChargeTypesAndMeters(Guid ownerId) =>
        db.Areas.Include(area => area.ChargeTypes).Include(area => area.Meters).Where(area => area.OwnerId == ownerId);
}
