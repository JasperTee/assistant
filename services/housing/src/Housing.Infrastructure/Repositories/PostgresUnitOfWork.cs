using Npgsql;

namespace Housing.Infrastructure.Repositories;

/// <summary>Saves a command's changes to PostgreSQL in one transaction.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresUnitOfWork(HousingDbContext db) : IUnitOfWork
{
    /// <inheritdoc/>
    /// <exception cref="SaveConflictException">A unique index refused the save: another command saved the same value first.</exception>
    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new SaveConflictException(exception);
        }
    }
}
