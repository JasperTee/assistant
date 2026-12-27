using Testcontainers.PostgreSql;

namespace Assistant.Infrastructure.Tests;

[CollectionDefinition(nameof(PostgresFixture))]
public sealed class PostgresSuite : ICollectionFixture<PostgresFixture>;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public AssistantDbContext Open() => new AssistantDbContext(new DbContextOptionsBuilder<AssistantDbContext>()
        .UseNpgsql(_postgres.GetConnectionString()).ConfigureWarnings(w => w.Default(WarningBehavior.Throw)).Options);

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using AssistantDbContext db = Open();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
}
