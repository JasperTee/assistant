namespace TelegramApp.Infrastructure.Database;

/// <summary>The owner's id in the housing service and their move-in rule, in the app's database.</summary>
/// <param name="contexts">Makes a context for each call.</param>
public sealed class PostgresHousingOwner(IDbContextFactory<TelegramDbContext> contexts) : IHousingOwner
{
    /// <inheritdoc/>
    public async Task<Guid?> GetAsync(CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        HousingOwner? owner = await db.HousingOwners.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return owner?.Id;
    }

    /// <inheritdoc/>
    public async Task SaveAsync(Guid id, CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        db.HousingOwners.RemoveRange(await db.HousingOwners.ToListAsync(cancellationToken));
        db.HousingOwners.Add(new HousingOwner(id));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> MoveInsOnAsync(CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.HousingOwners.AnyAsync(owner => owner.MoveInsOn, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task TurnMoveInsAsync(bool turnedOn, CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.HousingOwners.ExecuteUpdateAsync(owners => owners.SetProperty(owner => owner.MoveInsOn, turnedOn), cancellationToken);
    }
}
