using System.Text.Json;

namespace Assistant.Infrastructure.Tests;

public class McpToolClientTests
{
    private static ExecutionTask Lookup(string arguments = """{"number":"A01"}""") =>
        new ExecutionTask(FakeHttp.Operation, JsonElement.Parse(arguments));

    [Fact]
    public async Task InvokeAsync_AuthorizedRead_SendsOriginalTaskAndChecksScopeAgain()
    {
        using FakeHttp http = FakeHttp.Server("""{"content":[],"structuredContent":""" + FakeHttp.Invoice + "}");
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        Guid id = Guid.CreateVersion7();
        McpToolClient tools = new McpToolClient(catalog, (assistant, _) => assistant == id);
        ExecutionTask task = Lookup();

        Assert.Equal(RiskLevel.Read, await tools.GetAuthorizedRiskAsync(id, task, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tools.InvokeAsync(Guid.CreateVersion7(), task, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tools.InvokeAsync(id, Lookup("""{"number":"A01","number":"A02"}"""), default));
        Assert.Equal(0, http.Count("tools/call"));
        ToolResult result = await tools.InvokeAsync(id, task, default);

        Assert.Equal(task.Id, result.TaskId);
        Assert.Equal(FakeHttp.Invoice, result.Content);
        Assert.Equal(1, http.Count("tools/call"));
        Assert.Equal("invoice.get", http.Requests.Last()["params"]!["name"]!.GetValue<string>());
        Assert.Equal("A01", http.Requests.Last()["params"]!["arguments"]!["number"]!.GetValue<string>());
    }

    [Fact]
    public async Task InvokeAsync_ExplicitRejection_PreservesBusinessCodeOnly()
    {
        using FakeHttp http = FakeHttp.Server("""{"isError":true,"_meta":{"errorCode":411},"content":[{"type":"text","text":"private"}]}""");
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        McpToolClient tools = new McpToolClient(catalog, (_, _) => true);

        ToolException error = await Assert.ThrowsAsync<ToolException>(() => tools.InvokeAsync(Guid.CreateVersion7(), Lookup(), default));

        Assert.Equal(411, error.Code);
        Assert.Equal("housing", error.Service);
        Assert.DoesNotContain("private", error.Message);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("InternalServerError")]
    [InlineData("""{"isError":true,"content":[]}""")]
    [InlineData("""{"isError":true,"_meta":{"errorCode":0},"content":[]}""")]
    [InlineData("""{"content":[{"type":"text","text":"private"}]}""")]
    public async Task InvokeAsync_UncertainFailure_StopsWithoutRetry(string result)
    {
        using FakeHttp http = FakeHttp.Server(result);
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        McpToolClient tools = new McpToolClient(catalog, (_, _) => true);

        InfrastructureException error = await Assert.ThrowsAsync<InfrastructureException>(() => tools.InvokeAsync(Guid.CreateVersion7(), Lookup(), default));

        Assert.Same(InfrastructureException.McpUnavailable, error.Error);
        Assert.DoesNotContain("private", error.ToString());
        Assert.Equal(1, http.Count("tools/call"));
    }

    [Theory]
    [InlineData("Unauthorized")]
    [InlineData("Forbidden")]
    public async Task InvokeAsync_ServerDeniesAccess_ReportsDenied(string status)
    {
        using FakeHttp http = FakeHttp.Server(status);
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        McpToolClient tools = new McpToolClient(catalog, (_, _) => true);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tools.InvokeAsync(Guid.CreateVersion7(), Lookup(), default));

        Assert.Equal(1, http.Count("tools/call"));
    }
}
