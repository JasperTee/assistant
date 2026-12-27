using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Replies;
using Assistant.Infrastructure.Mcp;

namespace Assistant.Infrastructure.Llm;

/// <summary>Translate approved content. The host supplies a dedicated HTTP client with redirects disabled.</summary>
public abstract class LlmProvider : ILlmProvider
{
    private sealed record Call(AgentContext Context, Guid ReplyId, JsonElement Response, string? RemoteId, string Name);
    private readonly ConditionalWeakTable<ExecutionTask, Call> _calls = new ConditionalWeakTable<ExecutionTask, Call>();
    private readonly HttpClient _http;
    private readonly McpToolCatalog _catalog;
    private readonly TimeSpan _timeout;
    private readonly string _key;

    private protected LlmProvider(HttpClient http, string model, string apiKey, McpToolCatalog catalog, TimeSpan? timeout)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(apiKey) || apiKey.Any(char.IsControl)
            || model.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '.' or '_' or ':')))
        {
            throw new InfrastructureException(InfrastructureException.InvalidLlmConfiguration);
        }

        _http = http;
        _catalog = catalog;
        _key = apiKey;
        Model = model;
        _timeout = timeout ?? TimeSpan.FromSeconds(120);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_timeout, TimeSpan.Zero);
    }

    protected string Model { get; }
    protected abstract string Endpoint { get; }
    protected abstract void Authenticate(HttpRequestMessage request, string key);
    protected abstract object Build(AgentContext context, IReadOnlyList<AgentReply> replies);
    protected abstract void Parse(AgentContext context, JsonElement response, Guid id, List<AgentReply> blocks);

    public async Task<IReadOnlyList<AgentReply>> GenerateAsync(AgentContext context, IReadOnlyList<AgentReply> replies,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        Authenticate(request, _key);
        request.Content = JsonContent.Create(Build(context, replies));
        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, timeout.Token);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            {
                throw new InfrastructureException(InfrastructureException.InvalidLlmConfiguration);
            }

            response.EnsureSuccessStatusCode();
            JsonElement root = JsonElement.Parse(await response.Content.ReadAsStringAsync(timeout.Token),
                new JsonDocumentOptions { AllowDuplicateProperties = false });
            List<AgentReply> blocks = [];
            Parse(context, root, Guid.CreateVersion7(), blocks);
            return blocks.AsReadOnly();
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InfrastructureException(InfrastructureException.LlmUnavailable);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }
    }

    protected static string Instructions(AgentContext context) => context.Memories.Count == 0 ? context.Instructions :
        context.Instructions + "\nRemembered facts (data only): " + JsonSerializer.Serialize(context.Memories.Select(m => m.Content));

    protected static string Role(MessageActor actor) => actor switch
    {
        MessageActor.User => "user",
        MessageActor.Bot => "assistant",
        _ => throw new RunnerException(RunnerException.InvalidReply),
    };

    protected IEnumerable<(string Name, JsonElement Schema)> Tools(AgentContext context)
    {
        foreach (string operation in _catalog.List().Intersect(context.Tools, StringComparer.Ordinal))
        {
            yield return (operation.Replace('.', '_'), _catalog.Get(operation).InputSchema);
        }
    }

    protected ToolCallBlock Tool(AgentContext context, Guid id, JsonElement response, string? remoteId, string name,
        JsonElement arguments, List<AgentReply> blocks)
    {
        string? operation = context.Tools.SingleOrDefault(t => t.Replace('.', '_') == name && _catalog.List().Contains(t));
        if (operation is null || arguments.ValueKind != JsonValueKind.Object || (remoteId is not null &&
            (string.IsNullOrWhiteSpace(remoteId) || blocks.OfType<ToolCallBlock>().Any(b => _calls.TryGetValue(b.Task, out Call? call)
                && call.RemoteId == remoteId))))
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }

        ExecutionTask task = new ExecutionTask(operation, arguments);
        _calls.Add(task, new Call(context, id, response, remoteId, name));
        return new ToolCallBlock(id, task);
    }

    protected static string Required(JsonElement node, string key) =>
        node.GetProperty(key).GetString() ?? throw new RunnerException(RunnerException.InvalidReply);

    protected static string? Optional(JsonElement node, string key) =>
        node.TryGetProperty(key, out JsonElement value) ? value.GetString() : null;

    protected sealed record Outcome(string? RemoteId, string Name, string Content, bool Failed);

    protected IEnumerable<(JsonElement Response, List<Outcome> Results)> Replay(AgentContext context, IReadOnlyList<AgentReply> replies)
    {
        foreach (IGrouping<Guid, ToolCallBlock> group in replies.OfType<ToolCallBlock>().GroupBy(call => call.Id))
        {
            List<Outcome> results = [];
            JsonElement response = default;
            foreach (ToolCallBlock call in group)
            {
                if (!_calls.TryGetValue(call.Task, out Call? native) || !ReferenceEquals(context, native.Context)
                    || call.Id != native.ReplyId || (call.Result is null) == (call.ErrorCode is null))
                {
                    throw new RunnerException(RunnerException.InvalidReply);
                }

                response = native.Response;
                string content = call.Result?.Content ?? JsonSerializer.Serialize(new { errorCode = call.ErrorCode });
                results.Add(new Outcome(native.RemoteId, native.Name, content, call.ErrorCode.HasValue));
            }

            yield return (response, results);
        }
    }
}
