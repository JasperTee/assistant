using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Assistant.Infrastructure.Tests;

public class McpToolCatalogTests
{
    [Fact]
    public async Task LoadAsync_ApprovedTool_KeepsSessionAndPublishesNothingElse()
    {
        using FakeHttp http = FakeHttp.Server();
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);

        await catalog.LoadAsync(default);

        Assert.Equal("session", http.Sessions.Last());
        Assert.Equal(FakeHttp.Operation, Assert.Single(catalog.List()));
        Assert.Equal(RiskLevel.Read, catalog.Get(FakeHttp.Operation).Risk);
        Assert.Equal("string", catalog.Get(FakeHttp.Operation).InputSchema
            .GetProperty("properties").GetProperty("number").GetProperty("type").GetString());
        Assert.Throws<UnauthorizedAccessException>(() => catalog.Get("housing.invoice.void"));
    }

    [Theory]
    [InlineData("999", RiskLevel.Read)]
    [InlineData("WriteSelf", RiskLevel.Read)]
    [InlineData("Read", RiskLevel.WriteSelf)]
    public async Task LoadAsync_RiskDiffersFromApproval_DoesNotPublishTool(string declared, RiskLevel approved)
    {
        using FakeHttp http = FakeHttp.Server(risk: declared);
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client, risk: approved);

        await catalog.LoadAsync(default);

        Assert.Empty(catalog.List());
    }

    [Fact]
    public async Task LoadAsync_AnotherServiceAnswers_Stops()
    {
        using FakeHttp http = FakeHttp.Server();
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client, "market");

        InfrastructureException error = await Assert.ThrowsAsync<InfrastructureException>(() => catalog.LoadAsync(default));

        Assert.Same(InfrastructureException.McpUnavailable, error.Error);
        Assert.Equal(0, http.Count("tools/list"));
    }

    [Fact]
    public async Task RefreshAsync_ServerFails_KeepsPreviousToolsAndSession()
    {
        using FakeHttp http = FakeHttp.Server("InternalServerError");
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);

        await Assert.ThrowsAsync<InfrastructureException>(() => catalog.RefreshAsync(default));

        Assert.Equal(FakeHttp.Operation, Assert.Single(catalog.List()));
        Assert.Equal(1, http.Count("initialize"));
    }

    [Fact]
    public async Task RefreshAsync_SessionEnded_ConnectsAgain()
    {
        using FakeHttp http = FakeHttp.Server("NotFound");
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        await Assert.ThrowsAsync<InfrastructureException>(() => catalog.RefreshAsync(default));

        // the fake has no more answers, so only the new handshake is observed
        await Assert.ThrowsAsync<InfrastructureException>(() => catalog.RefreshAsync(default));

        Assert.Equal(2, http.Count("initialize"));
    }

    [Theory]
    [InlineData(RiskLevel.Forbidden)]
    [InlineData((RiskLevel)99)]
    public void McpServerOptions_RiskNeverAllowed_Throws(RiskLevel risk)
    {
        using HttpClient client = new HttpClient();

        Assert.Throws<ArgumentException>(() => FakeHttp.Catalog(client, risk: risk));
    }

    [Fact]
    public async Task InvokeAsync_OfficialServer_NegotiatesAndReturnsStructuredResult()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddMcpServer(options => options.ServerInfo = new Implementation { Name = "housing", Version = "1" })
            .WithHttpTransport()
            .WithListToolsHandler((_, _) => ValueTask.FromResult(new ListToolsResult
            {
                Tools = [new Tool
                {
                    Name = "invoice.get",
                    InputSchema = JsonElement.Parse("""{"type":"object","properties":{"number":{"type":"string"}}}"""),
                    Meta = new JsonObject { ["riskLevel"] = "Read" },
                }],
            }))
            .WithCallToolHandler((request, _) => ValueTask.FromResult(new CallToolResult
            {
                StructuredContent = JsonSerializer.SerializeToElement(new { number = request.Params!.Arguments!["number"] }),
            }));
        await using WebApplication app = builder.Build();
        app.MapMcp("/mcp");
        await app.StartAsync();
        using HttpClient client = app.GetTestClient();
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        ExecutionTask task = new ExecutionTask(FakeHttp.Operation, JsonElement.Parse("""{"number":"A01"}"""));

        ToolResult result = await new McpToolClient(catalog, (_, _) => true).InvokeAsync(Guid.CreateVersion7(), task, default);

        Assert.Equal("""{"number":"A01"}""", result.Content);
    }
}
