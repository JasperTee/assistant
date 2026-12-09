using System.Security.Cryptography;
using Testcontainers.PostgreSql;

namespace Housing.Infrastructure.Tests;

/// <summary>One PostgreSQL in Docker for every test class of the "postgres" collection; each test uses its own owner and area.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    /// <summary>A random key per test run: the model is built once per process, so every context of the run shares it.</summary>
    public static FieldCipher Cipher { get; } = new FieldCipher(RandomNumberGenerator.GetBytes(32));

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    /// <summary>A new context, like the one a single command gets.</summary>
    /// <returns>The context.</returns>
    public HousingDbContext NewDb()
    {
        DbContextOptionsBuilder<HousingDbContext> builder = new DbContextOptionsBuilder<HousingDbContext>();
        HousingDbContext.Configure(builder, _container.GetConnectionString());
        builder.ConfigureWarnings(warnings => warnings.Default(WarningBehavior.Throw)); // an EF Core warning fails the test
        return new HousingDbContext(builder.Options, Cipher);
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using HousingDbContext db = NewDb();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
}

[CollectionDefinition("postgres")]
public sealed class PostgresGroup : ICollectionFixture<PostgresFixture>;
