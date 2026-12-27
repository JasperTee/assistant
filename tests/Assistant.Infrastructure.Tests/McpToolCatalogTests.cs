using Assistant.Contracts;

namespace Assistant.Infrastructure.Tests;

public class McpToolCatalogTests
{
    private static readonly string[] Methods = ["initialize", "notifications/initialized", "tools/list"];

    [Fact]
    public async Task LoadAsync_TrustedSchema_KeepsSessionAndQualifiedOperation()
    {
        using FakeHttp http = FakeHttp.Server();
        using HttpClient client = new HttpClient(http);
        McpToolCatalog catalog = FakeHttp.Catalog(client);

        await catalog.LoadAsync(default);

        Assert.Equal(Methods,
            http.Requests.Select(r => r["method"]!.GetValue<string>()));
        Assert.Equal(new string?[] { null, "session", "session" }, http.Sessions);
        Assert.Equal(FakeHttp.Operation, Assert.Single(catalog.List()));
        Assert.Equal(RiskLevel.Read, catalog.Get(FakeHttp.Operation).Risk);
        Assert.Throws<UnauthorizedAccessException>(() => catalog.Get("other.invoice.get"));
    }

    [Theory]
    [InlineData("999", false)]
    [InlineData("WriteSelf", false)]
    [InlineData("Read", true)]
    public async Task LoadAsync_UnknownRiskOrContractDrift_DoesNotPublishTool(string risk, bool drift)
    {
        using FakeHttp http = FakeHttp.Server(risk: risk, drift: drift);
        using HttpClient client = new HttpClient(http);
        McpToolCatalog catalog = FakeHttp.Catalog(client);

        await catalog.LoadAsync(default);

        Assert.Empty(catalog.List());
    }
}
