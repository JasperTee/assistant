namespace Assistant.Infrastructure.Tests;

[Collection(nameof(PostgresFixture))]
public class AssistantDbContextTests(PostgresFixture fixture)
{
    private static readonly string[] Tables = ["assistant_tools", "assistants", "conversations", "execution_tasks", "memories", "messages", "schedules"];

    [Fact]
    public async Task Model_BuildsWithoutWarnings()
    {
        await using AssistantDbContext db = fixture.Open();
        Assert.Equal(Tables,
            db.Model.GetEntityTypes().Select(t => t.GetTableName()).Order(StringComparer.Ordinal));
        Assert.Equal(15, db.Database.GetCommandTimeout());
        Assert.True(await db.Database.CanConnectAsync());
    }

    [Fact]
    public async Task Migrations_MatchTheModel()
    {
        await using AssistantDbContext db = fixture.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
