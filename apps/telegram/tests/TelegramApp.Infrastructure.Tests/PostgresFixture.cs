using Testcontainers.PostgreSql;

namespace TelegramApp.Infrastructure.Tests;

/// <summary>One PostgreSQL in Docker for the tests of the "postgres" collection.</summary>
public sealed class PostgresFixture : IAsyncLifetime, IDbContextFactory<TelegramDbContext>
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public TelegramDbContext CreateDbContext()
    {
        DbContextOptionsBuilder<TelegramDbContext> builder = new DbContextOptionsBuilder<TelegramDbContext>();
        TelegramDbContext.Configure(builder, _container.GetConnectionString());
        builder.ConfigureWarnings(warnings => warnings.Default(WarningBehavior.Throw)); // an EF Core warning fails the test
        return new TelegramDbContext(builder.Options);
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using TelegramDbContext db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

[CollectionDefinition("postgres")]
public sealed class PostgresGroup : ICollectionFixture<PostgresFixture>;
