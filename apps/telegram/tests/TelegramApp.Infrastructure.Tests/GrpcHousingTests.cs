using System.Net;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace TelegramApp.Infrastructure.Tests;

public class GrpcHousingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsUp_TheServiceAnswers_SaysWhetherItServes(bool databaseUp)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2));
        builder.Services.AddGrpc();
        builder.Services.AddGrpcHealthChecks().AddCheck("database", () => databaseUp ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
        // the first check is made at once, not after the usual five seconds
        builder.Services.Configure<HealthCheckPublisherOptions>(options => options.Delay = TimeSpan.Zero);
        await using WebApplication service = builder.Build();
        service.MapGrpcHealthChecksService();
        await service.StartAsync();
        using GrpcChannel channel = GrpcChannel.ForAddress(service.Urls.First());

        Assert.Equal(databaseUp, await new GrpcHousing(channel).IsUpAsync(CancellationToken.None));
    }

    [Fact]
    public async Task IsUp_NobodyListens_False()
    {
        using GrpcChannel channel = GrpcChannel.ForAddress("http://localhost:1");

        Assert.False(await new GrpcHousing(channel).IsUpAsync(CancellationToken.None));
    }
}
