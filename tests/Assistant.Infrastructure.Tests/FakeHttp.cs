using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Assistant.Infrastructure.Tests;

internal sealed class FakeHttp(params string[] responses) : HttpMessageHandler
{
    public const string Operation = "housing.invoice.get";
    public const string Invoice = """{"number":"A01","year":2026,"month":1,"status":"Issued","total":"100","paid":"0","balance":"100"}""";
    private readonly Queue<string> _responses = new Queue<string>(responses);
    public List<JsonNode> Requests { get; } = [];
    public List<string?> Sessions { get; } = [];

    /// <summary>A server that still uses sessions and the initialize handshake, answering one call with <paramref name="result"/>.</summary>
    public static FakeHttp Server(string result = "{}", string risk = nameof(RiskLevel.Read))
    {
        JsonObject tool = new JsonObject
        {
            ["name"] = "invoice.get",
            ["inputSchema"] = JsonNode.Parse("""{"type":"object","properties":{"number":{"type":"string"}},"required":["number"]}"""),
            ["_meta"] = new JsonObject { ["riskLevel"] = risk },
        };
        JsonNode unapproved = tool.DeepClone();
        unapproved["name"] = "invoice.void";
        return new FakeHttp(
            """{"protocolVersion":"2025-11-25","capabilities":{"tools":{}},"serverInfo":{"name":"housing","version":"1"}}""",
            new JsonObject { ["tools"] = new JsonArray(tool, unapproved) }.ToJsonString(), result);
    }

    public static McpToolCatalog Catalog(HttpClient client, string name = "housing", RiskLevel risk = RiskLevel.Read) =>
        new McpToolCatalog([new McpServerOptions(name, new Uri("https://housing.invalid/mcp"), client,
            new Dictionary<string, RiskLevel> { ["invoice.get"] = risk })]);

    public int Count(string method) => Requests.Count(request => request["method"]?.GetValue<string>() == method);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is null)
        {
            // the client closes its session
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        JsonNode body = JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken))!;
        Requests.Add(body);
        Sessions.Add(request.Headers.TryGetValues("Mcp-Session-Id", out IEnumerable<string>? values) ? values.Single() : null);
        string? method = body["method"]?.GetValue<string>();
        if (method is not null && body["id"] is null)
        {
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        }

        if (method == "server/discover")
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(new JsonObject
                {
                    ["jsonrpc"] = "2.0",
                    ["id"] = body["id"]!.DeepClone(),
                    ["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Method not found" },
                }.ToJsonString(), Encoding.UTF8, "application/json"),
            };
        }

        string payload = _responses.Dequeue();
        if (payload == "timeout")
        {
            throw new TaskCanceledException();
        }

        if (Enum.TryParse(payload, out HttpStatusCode status))
        {
            return new HttpResponseMessage(status) { Content = new StringContent("private") };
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
