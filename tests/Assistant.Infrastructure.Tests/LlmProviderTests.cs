using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Replies;

namespace Assistant.Infrastructure.Tests;

public class LlmProviderTests
{
    private static ILlmProvider Create(string provider, HttpClient http, McpToolCatalog catalog, string model = "test-model") =>
        provider switch
        {
            "OpenAI" => new OpenAiLlmProvider(http, model, "fixture", catalog),
            "Claude" => new ClaudeLlmProvider(http, model, "fixture", catalog),
            "Gemini" => new GeminiLlmProvider(http, model, "fixture", catalog),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };

    private static AgentContext Context()
    {
        Conversation chat = new Conversation();
        chat.Append(MessageActor.User, "Lookup", DateTimeOffset.UtcNow);
        return new AgentContext("Read.", [], chat.Messages, [FakeHttp.Operation, "unregistered.tool"]);
    }

    [Theory]
    [InlineData("OpenAI",
        """{"output":[{"type":"function_call","call_id":"remote-1","name":"housing_invoice_get","arguments":"{\"number\":\"A01\"}"}]}""",
        """{"output":[{"type":"message","content":[{"type":"output_text","text":"Done"}]}]}""")]
    [InlineData("Claude",
        """{"content":[{"type":"tool_use","id":"remote-1","name":"housing_invoice_get","input":{"number":"A01"}}]}""",
        """{"content":[{"type":"text","text":"Done"}]}""")]
    [InlineData("Gemini",
        """{"candidates":[{"content":{"role":"model","parts":[{"thoughtSignature":"opaque","functionCall":{"name":"housing_invoice_get","id":"remote-1","args":{"number":"A01"}}}]}}]}""",
        """{"candidates":[{"content":{"parts":[{"text":"Done"}]}}]}""")]
    public async Task GenerateAsync_TwoRounds_ReplaysProviderCallAndUsesLocalTaskId(string name, string first, string second)
    {
        using FakeHttp server = FakeHttp.Server();
        using HttpClient tools = new HttpClient(server);
        await using McpToolCatalog catalog = FakeHttp.Catalog(tools);
        await catalog.LoadAsync(default);
        using FakeHttp http = new FakeHttp(first, second);
        using HttpClient client = new HttpClient(http);
        ILlmProvider provider = Create(name, client, catalog);
        AgentContext context = Context();

        ToolCallBlock call = Assert.IsType<ToolCallBlock>(Assert.Single(await provider.GenerateAsync(context, [], default)));
        Assert.Equal(FakeHttp.Operation, call.Task.Operation);
        Assert.Equal("A01", call.Task.Arguments.GetProperty("number").GetString());
        Assert.Equal(7, call.Task.Id.Version);
        ToolCallBlock completed = call.WithResult(new ToolResult(call.Task.Id, "approved-result"));
        IReadOnlyList<AgentReply> answer = await provider.GenerateAsync(context, [completed], default);

        Assert.Equal("Done", Assert.IsType<TextBlock>(Assert.Single(answer)).Content);
        Assert.DoesNotContain("unregistered", http.Requests[0].ToJsonString());
        string replay = http.Requests[1].ToJsonString();
        Assert.Contains("remote-1", replay);
        Assert.Contains("approved-result", replay);
        Assert.DoesNotContain(call.Task.Id.ToString(), replay);
        Assert.DoesNotContain("fixture", replay);
        if (name == "Gemini")
        {
            Assert.Contains("opaque", replay);
        }
    }

    [Fact]
    public async Task GenerateAsync_MultipleCalls_PreservesOrderAndDoesNotLeakAcrossTurns()
    {
        using FakeHttp server = FakeHttp.Server();
        using HttpClient tools = new HttpClient(server);
        await using McpToolCatalog catalog = FakeHttp.Catalog(tools);
        await catalog.LoadAsync(default);
        using FakeHttp http = new FakeHttp(
            """{"content":[{"type":"tool_use","id":"a","name":"housing_invoice_get","input":{"number":"A"}},{"type":"tool_use","id":"b","name":"housing_invoice_get","input":{"number":"B"}}]}""",
            """{"content":[{"type":"text","text":"Done"}]}""", """{"content":[{"type":"text","text":"Next"}]}""");
        using HttpClient client = new HttpClient(http);
        ILlmProvider provider = Create("Claude", client, catalog);
        AgentContext context = Context();
        ToolCallBlock[] calls = (await provider.GenerateAsync(context, [], default)).Cast<ToolCallBlock>().ToArray();

        await provider.GenerateAsync(context, [calls[0].WithError(411), calls[1].WithError(412)], default);
        await provider.GenerateAsync(Context(), [], default);

        string replay = http.Requests[1].ToJsonString();
        Assert.True(replay.IndexOf("411", StringComparison.Ordinal) < replay.IndexOf("412", StringComparison.Ordinal));
        Assert.DoesNotContain("411", http.Requests[2].ToJsonString());
    }

    [Theory]
    [InlineData("OpenAI")]
    [InlineData("Claude")]
    [InlineData("Gemini")]
    public async Task GenerateAsync_TimeoutOrCancellation_SeparatesFailures(string name)
    {
        using FakeHttp http = new FakeHttp("timeout");
        using HttpClient client = new HttpClient(http);
        await using McpToolCatalog catalog = new McpToolCatalog([]);
        ILlmProvider provider = Create(name, client, catalog);
        InfrastructureException invalid = Assert.Throws<InfrastructureException>(() => Create(name, client, catalog, " "));
        Assert.Same(InfrastructureException.InvalidLlmConfiguration, invalid.Error);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GenerateAsync(Context(), [], new CancellationToken(true)));
        InfrastructureException timeout = await Assert.ThrowsAsync<InfrastructureException>(() => provider.GenerateAsync(Context(), [], default));

        Assert.Same(InfrastructureException.LlmUnavailable, timeout.Error);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task GenerateAsync_ToolOutsideContext_RejectsEvenIfDiscovered()
    {
        using FakeHttp server = FakeHttp.Server();
        using HttpClient tools = new HttpClient(server);
        await using McpToolCatalog catalog = FakeHttp.Catalog(tools);
        await catalog.LoadAsync(default);
        using FakeHttp http = new FakeHttp("""{"content":[{"type":"tool_use","id":"a","name":"housing_invoice_get","input":{"number":"A"}}]}""");
        using HttpClient client = new HttpClient(http);
        ILlmProvider provider = Create("Claude", client, catalog);

        RunnerException error = await Assert.ThrowsAsync<RunnerException>(() =>
            provider.GenerateAsync(Context() with { Tools = [] }, [], default));

        Assert.Same(RunnerException.InvalidReply, error.Error);
        Assert.DoesNotContain("housing_invoice_get", http.Requests.Single().ToJsonString());
    }
}
