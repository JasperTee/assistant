using System.Text.Json;
using Assistant.Contracts;

namespace Assistant.Infrastructure.Tests;

public class McpToolClientTests
{
    private static ExecutionTask Lookup() => new ExecutionTask(FakeHttp.Operation, JsonElement.Parse("""{"number":"A01"}"""));

    [Fact]
    public async Task InvokeAsync_ValidatedRead_UsesOriginalTaskAndChecksScopeAgain()
    {
        using FakeHttp http = FakeHttp.Server("""{"content":[],"structuredContent":""" + FakeHttp.Invoice + "}");
        using HttpClient client = new HttpClient(http);
        McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        Guid id = Guid.CreateVersion7();
        McpToolClient tools = new McpToolClient(catalog, (assistant, _) => assistant == id);
        ExecutionTask task = Lookup();

        Assert.Equal(RiskLevel.Read, await tools.GetAuthorizedRiskAsync(id, task, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tools.InvokeAsync(Guid.CreateVersion7(), task, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tools.InvokeAsync(id,
            new ExecutionTask(FakeHttp.Operation, JsonElement.Parse("""{"number":"A01","owner":"x"}""")), default));
        ToolResult result = await tools.InvokeAsync(id, task, default);

        Assert.Equal(task.Id, result.TaskId);
        Assert.Equal("A01", JsonElement.Parse(result.Content).GetProperty("number").GetString());
        Assert.Equal(4, http.Requests.Count);
        Assert.Equal("invoice.get", http.Requests.Last()["params"]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task InvokeAsync_ExplicitRejection_PreservesBusinessCodeOnly()
    {
        using FakeHttp http = FakeHttp.Server("""{"isError":true,"_meta":{"errorCode":411},"content":[{"type":"text","text":"private"}]}""");
        using HttpClient client = new HttpClient(http);
        McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        McpToolClient tools = new McpToolClient(catalog, (_, _) => true);

        ToolException error = await Assert.ThrowsAsync<ToolException>(() => tools.InvokeAsync(Guid.CreateVersion7(), Lookup(), default));

        Assert.Equal(411, error.Code);
        Assert.Equal("housing", error.Service);
        Assert.DoesNotContain("private", error.Message);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("""{"isError":true}""")]
    [InlineData("""{"structuredContent":{"number":"A01"}}""")]
    public async Task InvokeAsync_UncertainFailure_StopsWithoutRetry(string result)
    {
        using FakeHttp http = FakeHttp.Server(result);
        using HttpClient client = new HttpClient(http);
        McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);
        McpToolClient tools = new McpToolClient(catalog, (_, _) => true);

        InfrastructureException error = await Assert.ThrowsAsync<InfrastructureException>(() => tools.InvokeAsync(Guid.CreateVersion7(), Lookup(), default));

        Assert.Same(InfrastructureException.McpUnavailable, error.Error);
        Assert.Equal(4, http.Requests.Count);
    }

    [Fact]
    public async Task InvokeAsync_ValidInvoiceForWrongNumber_RejectsResponse()
    {
        string invoice = FakeHttp.Invoice.Replace("A01", "A02", StringComparison.Ordinal);
        using FakeHttp http = FakeHttp.Server("""{"content":[],"structuredContent":""" + invoice + "}");
        using HttpClient client = new HttpClient(http);
        McpToolCatalog catalog = FakeHttp.Catalog(client);
        await catalog.LoadAsync(default);

        RunnerException error = await Assert.ThrowsAsync<RunnerException>(() =>
            new McpToolClient(catalog, (_, _) => true).InvokeAsync(Guid.CreateVersion7(), Lookup(), default));

        Assert.Same(RunnerException.InvalidToolResult, error.Error);
    }
}
