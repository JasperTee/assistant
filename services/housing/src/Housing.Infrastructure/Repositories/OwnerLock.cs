using Microsoft.EntityFrameworkCore.Storage;

namespace Housing.Infrastructure.Repositories;

/// <summary>
/// One call at a time for each owner (ADR-50): a call opens its transaction and waits for a PostgreSQL lock held for that owner
/// until the transaction ends, before it loads anything. A second call of the same owner then loads what the first one saved, so
/// two payments at once cannot both pass the balance check, and two issues at once cannot count the same invoice number. Other
/// owners never wait.
/// </summary>
/// <param name="db">The call's database context.</param>
public sealed class OwnerLock(HousingDbContext db)
{
    /// <summary>Open the call's transaction and wait for the owner's turn; commit it once the call worked.</summary>
    /// <param name="ownerId">The owner the call is for.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>The call's transaction; disposing it without a commit undoes everything.</returns>
    public async Task<IDbContextTransaction> TakeAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // the random half of the id; two owners sharing a key would only wait for each other
        long key = BitConverter.ToInt64(ownerId.ToByteArray(), 8);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
        return transaction;
    }
}
