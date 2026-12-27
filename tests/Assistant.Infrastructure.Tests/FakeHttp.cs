using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Assistant.Contracts;

namespace Assistant.Infrastructure.Tests;

internal sealed class FakeHttp(params string[] responses) : HttpMessageHandler
{
    public const string Operation = "housing.invoice.get";
    public const string Invoice = """{"number":"A01","year":2026,"month":1,"status":"Issued","total":"100","paid":"0","balance":"100"}""";
    private readonly Queue<string> _responses = new Queue<string>(responses);
    public List<JsonNode> Requests { get; } = [];
    public List<string?> Sessions { get; } = [];

    public static FakeHttp Server(string result = "{}", string risk = nameof(RiskLevel.Read), bool drift = false)
    {
        JsonNode Schema(string name)
        {
            using Stream file = typeof(McpServerOptions).Assembly.GetManifestResourceStream("housing." + name + ".schema.json")!;
            return JsonNode.Parse(file)!;
        }

        JsonObject tool = new JsonObject
        {
            ["name"] = "invoice.get",
            ["inputSchema"] = drift ? new JsonObject() : Schema("get-invoice-request"),
            ["outputSchema"] = Schema("invoice"),
            ["_meta"] = new JsonObject { ["riskLevel"] = risk },
        };
        return new FakeHttp(
            """{"protocolVersion":"2025-11-25","capabilities":{"tools":{}},"serverInfo":{"name":"housing","version":"1"}}""",
            new JsonObject { ["tools"] = new JsonArray(tool) }.ToJsonString(), result);
    }

    public static McpToolCatalog Catalog(HttpClient client) =>
        new McpToolCatalog([new McpServerOptions("housing", new Uri("https://housing.invalid/mcp"), client)]);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        JsonNode body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
        Requests.Add(body);
        Sessions.Add(request.Headers.TryGetValues("Mcp-Session-Id", out IEnumerable<string>? values) ? values.Single() : null);
        string? method = body["method"]?.GetValue<string>();
        if (method == "notifications/initialized")
        {
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        }

        string payload = _responses.Dequeue();
        if (payload == "timeout")
        {
            throw new TaskCanceledException();
        }

        if (method is not null)
        {
            payload = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = body["id"]!.DeepClone(),
                ["result"] = JsonNode.Parse(payload)
            }.ToJsonString();
        }

        HttpResponseMessage response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        if (method == "initialize")
        {
            response.Headers.Add("Mcp-Session-Id", "session");
        }

        return response;
    }
}
