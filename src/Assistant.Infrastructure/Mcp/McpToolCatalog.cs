using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Assistant.Infrastructure.Mcp;

/// <summary>Discover the approved tools for a single authenticated scope and keep their sessions open until disposed.</summary>
public sealed class McpToolCatalog : IAsyncDisposable
{
    private sealed record Entry(McpServerOptions Server, McpClient Client, string Name, RiskLevel Risk, JsonElement Schema);

    private readonly McpServerOptions[] _servers;
    private readonly Dictionary<string, McpClient> _clients = new Dictionary<string, McpClient>(StringComparer.Ordinal);
    private readonly SemaphoreSlim _refresh = new SemaphoreSlim(1, 1);
    private volatile Dictionary<string, Entry> _tools = new Dictionary<string, Entry>(StringComparer.Ordinal);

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

    /// <summary>Replace the catalog once every server has answered. Reconnect the sessions that have ended.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _refresh.WaitAsync(cancellationToken);
        try
        {
            Dictionary<string, Entry> tools = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (McpServerOptions server in _servers)
            {
                McpClient client = await ConnectAsync(server, cancellationToken);
                IList<McpClientTool> offered = await SendAsync(server,
                    async token => await client.ListToolsAsync(cancellationToken: token), cancellationToken);
                foreach (Tool tool in offered.Select(item => item.ProtocolTool))
                {
                    // the service must declare the same risk as the host approved
                    if (server.Tools.TryGetValue(tool.Name, out RiskLevel risk) && DeclaredRisk(tool) == risk.ToString()
                        && !tools.TryAdd($"{server.Name}.{tool.Name}", new Entry(server, client, tool.Name, risk, tool.InputSchema)))
                    {
                        throw Failure();
                    }
                }
            }

            _tools = tools;
        }
        finally
        {
            _refresh.Release();
        }
    }

    internal async Task<(string Service, CallToolResult Result)> CallAsync(ExecutionTask task, CancellationToken cancellationToken)
    {
        Entry entry = Find(task.Operation);
        CallToolRequestParams request = new CallToolRequestParams
        {
            Name = entry.Name,
            Arguments = task.Arguments.EnumerateObject().ToDictionary(item => item.Name, item => item.Value, StringComparer.Ordinal),
        };
        CallToolResult result = await SendAsync(entry.Server,
            async token => await entry.Client.CallToolAsync(request, token), cancellationToken);
        return (entry.Server.Name, result);
    }

    public async ValueTask DisposeAsync()
    {
        _tools = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (McpClient client in _clients.Values)
        {
            await client.DisposeAsync();
        }

        _clients.Clear();
        _refresh.Dispose();
    }

    private async Task<McpClient> ConnectAsync(McpServerOptions server, CancellationToken cancellationToken)
    {
        if (_clients.TryGetValue(server.Name, out McpClient? open))
        {
            if (!open.Completion.IsCompleted)
            {
                return open;
            }

            _clients.Remove(server.Name);
            await open.DisposeAsync();
        }

        HttpClientTransport transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = server.Endpoint,
            TransportMode = HttpTransportMode.StreamableHttp,
            EnableStandaloneGetStream = false,
        }, server.Client);
        McpClientOptions options = new McpClientOptions
        {
            ClientInfo = new Implementation { Name = "assistant", Version = "1" },
            InitializationTimeout = server.Timeout,
        };
        McpClient client = await SendAsync(server,
            async token => await McpClient.CreateAsync(transport, options, cancellationToken: token), cancellationToken);
        if (client.ServerInfo?.Name != server.Name)
        {
            await client.DisposeAsync();
            throw Failure();
        }

        _clients.Add(server.Name, client);
        return client;
    }

    // one attempt within the server's time limit; the SDK's messages can quote a response, so they are dropped
    private static async Task<T> SendAsync<T>(McpServerOptions server, Func<CancellationToken, Task<T>> send,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(server.Timeout);
        try
        {
            return await send(timeout.Token);
        }
        catch (HttpRequestException error) when (error.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new UnauthorizedAccessException();
        }
        catch (Exception error) when (error is HttpRequestException or McpException or IOException or JsonException
            or ArgumentException or InvalidOperationException or NotSupportedException or OperationCanceledException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw Failure();
        }
    }

    private static string? DeclaredRisk(Tool tool) =>
        tool.Meta?["riskLevel"] is JsonValue value && value.TryGetValue(out string? risk) ? risk : null;

    private static InfrastructureException Failure() => new InfrastructureException(InfrastructureException.McpUnavailable);
}
