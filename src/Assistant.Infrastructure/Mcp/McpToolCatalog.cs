using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Assistant.Contracts;

namespace Assistant.Infrastructure.Mcp;

/// <summary>Discover approved tool contracts for a single authenticated scope.</summary>
public sealed class McpToolCatalog
{
    internal const string InvoiceOperation = "housing.invoice.get";
    private const string Version = "2025-11-25";
    private static readonly JsonElement InvoiceInput = Schema("get-invoice-request");
    private static readonly JsonElement InvoiceOutput = Schema("invoice");
    private readonly McpServerOptions[] _servers;
    private volatile Dictionary<string, Entry> _tools = new Dictionary<string, Entry>(StringComparer.Ordinal);

    private sealed record Entry(McpServerOptions Server, string? Session, string Name, RiskLevel Risk, JsonElement Schema);

    public McpToolCatalog(IEnumerable<McpServerOptions> servers)
    {
        ArgumentNullException.ThrowIfNull(servers);
        _servers = servers.ToArray();
        if (_servers.DistinctBy(server => server.Name, StringComparer.Ordinal).Count() != _servers.Length)
        {
            throw new ArgumentException("Each registered server needs a unique name.", nameof(servers));
        }
    }

    public IReadOnlyList<string> List() => _tools.Keys.Order(StringComparer.Ordinal).ToArray();

    public (RiskLevel Risk, JsonElement InputSchema) Get(string operation)
    {
        Entry entry = Find(operation);
        return (entry.Risk, entry.Schema);
    }

    private Entry Find(string operation) => _tools.TryGetValue(operation, out Entry? entry)
        ? entry : throw new UnauthorizedAccessException();

    public Task LoadAsync(CancellationToken cancellationToken) => RefreshAsync(cancellationToken);

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<string, Entry> tools = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (McpServerOptions server in _servers)
        {
            (JsonElement hello, string? session) = await SendAsync(server, null, "initialize", new
            {
                protocolVersion = Version,
                capabilities = new { },
                clientInfo = new { name = "assistant", version = "1" },
            }, cancellationToken);
            if (Text(hello, "protocolVersion") != Version || !hello.TryGetProperty("serverInfo", out JsonElement info)
                || Text(info, "name") != server.Name || !hello.TryGetProperty("capabilities", out JsonElement capabilities)
                || capabilities.ValueKind != JsonValueKind.Object || !capabilities.TryGetProperty("tools", out JsonElement support)
                || support.ValueKind != JsonValueKind.Object)
            {
                throw Failure();
            }

            await SendAsync(server, session, "notifications/initialized", new { }, cancellationToken);
            HashSet<string> cursors = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            string? cursor = null;
            do
            {
                (JsonElement page, _) = await SendAsync(server, session, "tools/list", cursor is null ? new { } : new { cursor }, cancellationToken);
                if (!page.TryGetProperty("tools", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
                {
                    throw Failure();
                }

                foreach (JsonElement tool in list.EnumerateArray())
                {
                    string name = Text(tool, "name") ?? throw Failure();
                    if (!names.Add(name))
                    {
                        throw Failure();
                    }

                    // only this read has a reviewed input, output and recipient contract
                    if (server.Name == "housing" && name == "invoice.get"
                        && tool.TryGetProperty("_meta", out JsonElement meta) && Text(meta, "riskLevel") == nameof(RiskLevel.Read)
                        && tool.TryGetProperty("inputSchema", out JsonElement input) && JsonElement.DeepEquals(input, InvoiceInput)
                        && tool.TryGetProperty("outputSchema", out JsonElement output) && JsonElement.DeepEquals(output, InvoiceOutput))
                    {
                        tools.Add(InvoiceOperation, new Entry(server, session, name, RiskLevel.Read, InvoiceInput));
                    }
                }

                cursor = Text(page, "nextCursor");
                if (cursor is not null && (!cursors.Add(cursor) || cursors.Count > 1000))
                {
                    throw Failure();
                }
            } while (cursor is not null);
        }

        _tools = tools;
    }

    internal async Task<JsonElement> CallAsync(ExecutionTask task, CancellationToken cancellationToken)
    {
        Entry entry = Find(task.Operation);
        (JsonElement result, _) = await SendAsync(entry.Server, entry.Session, "tools/call",
            new { name = entry.Name, arguments = task.Arguments }, cancellationToken);
        return result;
    }

    private static async Task<(JsonElement Result, string? Session)> SendAsync(McpServerOptions server, string? session,
        string method, object parameters, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(server.Timeout);
        string id = Guid.CreateVersion7().ToString();
        bool notify = method == "notifications/initialized";
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, server.Endpoint);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        if (method != "initialize")
        {
            request.Headers.Add("MCP-Protocol-Version", Version);
            if (session is not null)
            {
                request.Headers.Add("Mcp-Session-Id", session);
            }
        }

        request.Content = notify ? JsonContent.Create(new { jsonrpc = "2.0", method, @params = parameters })
            : JsonContent.Create(new { jsonrpc = "2.0", id, method, @params = parameters });
        try
        {
            using HttpResponseMessage response = await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new UnauthorizedAccessException();
            }

            response.EnsureSuccessStatusCode();
            if (notify)
            {
                return (default, session);
            }

            if (method == "initialize" && response.Headers.TryGetValues("Mcp-Session-Id", out IEnumerable<string>? values))
            {
                session = values.Single();
                if (session.Length == 0 || session.Any(c => c is < '!' or > '~'))
                {
                    throw Failure();
                }
            }

            JsonElement envelope = await ReadAsync(response.Content, id, timeout.Token);
            if (Text(envelope, "jsonrpc") != "2.0" || Text(envelope, "id") != id || envelope.TryGetProperty("error", out _)
                || !envelope.TryGetProperty("result", out JsonElement result) || result.ValueKind != JsonValueKind.Object)
            {
                throw Failure();
            }

            return (result, session);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or InvalidOperationException
            or OperationCanceledException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw Failure();
        }
    }

    private static async Task<JsonElement> ReadAsync(HttpContent content, string id, CancellationToken cancellationToken)
    {
        JsonDocumentOptions options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        if (content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            using Stream stream = await content.ReadAsStreamAsync(cancellationToken);
            await foreach (SseItem<string> item in SseParser.Create(stream).EnumerateAsync(cancellationToken))
            {
                if (item.Data.Length == 0)
                {
                    continue;
                }

                JsonElement message = JsonElement.Parse(item.Data, options);
                if (Text(message, "id") == id)
                {
                    return message;
                }
            }

            throw Failure();
        }

        return JsonElement.Parse(await content.ReadAsStringAsync(cancellationToken), options);
    }

    private static string? Text(JsonElement node, string name) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(name, out JsonElement property)
            && property.ValueKind == JsonValueKind.String ? property.GetString() : null;

    private static JsonElement Schema(string name)
    {
        using Stream stream = typeof(McpToolCatalog).Assembly.GetManifestResourceStream($"housing.{name}.schema.json")!;
        using JsonDocument document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }

    private static InfrastructureException Failure() => new InfrastructureException(InfrastructureException.McpUnavailable);
}
