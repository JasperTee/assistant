namespace TelegramApp.Infrastructure.Tests;

[Collection("postgres")]
public class PostgresHandledUpdatesTests(PostgresFixture postgres)
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static readonly DateTimeOffset Noon = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private PostgresHandledUpdates At(DateTimeOffset now) => new PostgresHandledUpdates(postgres, new Clock(now));

    [Fact]
    public async Task TryTake_SameUpdateTwice_OnlyTheFirstTime()
    {
        Assert.True(await At(Noon).TryTakeAsync("twice", 1, CancellationToken.None));
        Assert.False(await At(Noon).TryTakeAsync("twice", 1, CancellationToken.None));

        // each bot has its own numbers
        Assert.True(await At(Noon).TryTakeAsync("another", 1, CancellationToken.None));
    }

    [Fact]
    public async Task TryTake_DaysLater_TheOldOnesAreForgotten()
    {
        await At(Noon).TryTakeAsync("old", 1, CancellationToken.None);
        await At(Noon.AddDays(2)).TryTakeAsync("old", 2, CancellationToken.None);

        await At(Noon.AddDays(4)).TryTakeAsync("old", 3, CancellationToken.None);

        await using TelegramDbContext db = postgres.CreateDbContext();
        Assert.Equal([2L, 3L], await db.HandledUpdates.Where(update => update.Bot == "old").Select(update => update.UpdateId).Order().ToListAsync());
    }

    [Fact]
    public async Task Migrations_MatchTheModel()
    {
        await using TelegramDbContext db = postgres.CreateDbContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
