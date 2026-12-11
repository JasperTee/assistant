namespace TelegramApp.Infrastructure.Database;

/// <summary>The updates taken, in the app's database.</summary>
/// <param name="contexts">Makes a context for each call: the bots run for months, a context must not.</param>
/// <param name="time">The clock.</param>
public sealed class PostgresHandledUpdates(IDbContextFactory<TelegramDbContext> contexts, TimeProvider time) : IHandledUpdates
{
    // Telegram delivers an update again for 24 hours at most
    private static readonly TimeSpan Kept = TimeSpan.FromDays(3);

    /// <inheritdoc/>
    public async Task<bool> TryTakeAsync(string bot, long updateId, CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset oldest = now - Kept;
        await db.HandledUpdates.Where(update => update.TakenAt < oldest).ExecuteDeleteAsync(cancellationToken);
        int added = await db.Database.ExecuteSqlAsync(
            $"INSERT INTO handled_updates (bot, update_id, taken_at) VALUES ({bot}, {updateId}, {now}) ON CONFLICT DO NOTHING", cancellationToken);
        return added == 1;
    }
}
