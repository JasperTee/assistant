using System.Security.Cryptography;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace Housing.Api.Tests;

/// <summary>The service started in memory over one PostgreSQL in Docker, as the app reaches it; each test makes its own owner.</summary>
public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
    private WebApplicationFactory<Program>? _factory;

    /// <summary>A channel to the service.</summary>
    public GrpcChannel Channel { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting($"ConnectionStrings:{HousingSetup.ConnectionName}", _container.GetConnectionString());
            builder.UseSetting(HousingSetup.FieldKeySetting, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        });
        Channel = GrpcChannel.ForAddress(_factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = _factory.Server.CreateHandler() });
    }

    public async Task DisposeAsync()
    {
        Channel.Dispose();
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}

[CollectionDefinition("api")]
public sealed class ApiGroup : ICollectionFixture<ApiFixture>;
