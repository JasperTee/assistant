namespace TelegramApp.Infrastructure.Database;

/// <summary>What the LLM has cost, in the app's database.</summary>
/// <param name="contexts">Makes a context for each call.</param>
public sealed class PostgresLlmSpending(IDbContextFactory<TelegramDbContext> contexts) : ILlmSpending
{
    /// <inheritdoc/>
    public async Task<decimal> GetAsync(DateOnly month, CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.LlmSpending.Where(spending => spending.Month == month).Select(spending => spending.Cost).SingleOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<decimal> AddAsync(DateOnly month, decimal cost, CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO llm_spending (month, cost) VALUES ({month}, {cost}) ON CONFLICT (month) DO UPDATE SET cost = llm_spending.cost + excluded.cost",
            cancellationToken);
        return await GetAsync(month, cancellationToken);
    }
}
