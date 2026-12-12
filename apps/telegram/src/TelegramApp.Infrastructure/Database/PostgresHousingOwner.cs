namespace TelegramApp.Infrastructure.Database;

/// <summary>The owner's id in the housing service, in the app's database.</summary>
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
}
