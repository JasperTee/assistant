namespace Housing.Infrastructure.Repositories;

/// <summary>Saves a command's changes to PostgreSQL in one transaction.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresUnitOfWork(HousingDbContext db) : IUnitOfWork
{
    /// <inheritdoc/>
    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
