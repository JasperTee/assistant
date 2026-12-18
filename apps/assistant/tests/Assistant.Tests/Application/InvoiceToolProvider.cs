using System.Text.Json;
using Assistant.Application.Ports;
using Assistant.Application.Tools;
using Assistant.Contracts;
using Assistant.Domain.Reliability;
using Housing.Contracts.V1;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

/// <summary>Simulates MCP tools/list and tools/call with a separately bound service and owner.</summary>
internal sealed class InvoiceToolProvider(ReadScenario scenario) : IToolProvider
{
    internal string Service { get; set; } = Schema.Service;
    internal int Version { get; set; } = Read.Version;
    internal string Listing { get; set; } = ListResult(Schema.InputSchema, Schema.OutputSchema);
    internal string Reply { get; set; } = Success(InvoiceContractTests.Samples("invoices.jsonl")[0]);
    internal List<string> Calls { get; } = [];

    internal static string ListResult(string input, string output, bool duplicate = false)
    {
        string tool = "{\"name\":\"invoice.get\",\"inputSchema\":" + input + ",\"outputSchema\":" + output + "}";
        return "{\"tools\":[" + tool + (duplicate ? "," + tool : "") + "]}";
    }

    internal static string Success(string invoice) =>
        "{\"isError\":false,\"content\":[],\"structuredContent\":" + invoice + "}";

    internal static string LocalSchema(string name) =>
        Normalize(Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "v1", name + ".schema.json"))));

    private static JsonElement Parse(string json) =>
        JsonElement.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });

    private static string Normalize(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => JsonSerializer.Serialize(property.Name) + ":" + Normalize(property.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Normalize)) + "]",
        JsonValueKind.String => JsonSerializer.Serialize(element.GetString()),
        _ => element.GetRawText(),
    };

    private bool Matches(string service)
    {
        if (service != Schema.Service || service != Service || Version != Read.Version)
        {
            return false;
        }

        try
        {
            JsonElement tools = Parse(Listing).GetProperty("tools");
            return tools.GetArrayLength() == 1 && tools[0].GetProperty("name").GetString() == Read.Operation
                && Normalize(tools[0].GetProperty("inputSchema")) == Schema.InputSchema
                && Normalize(tools[0].GetProperty("outputSchema")) == Schema.OutputSchema;
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return false;
        }
    }

    public Task<IReadOnlyList<ToolDefinition.Schema>> ListAsync(string service, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<ToolDefinition.Schema>>(Matches(service) ? [Schema] : []);
    }

    public Task<ToolResult> InvokeAsync(ToolDefinition.Schema expected, ToolCall proposal, Guid serviceOwnerId,
        Attempt attempt, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ToolResult Failure(OutgoingMessage.Failure reason) =>
            new ToolResult.Failure(expected, serviceOwnerId, attempt.Id, new OutgoingMessage.Failed(reason));

        if (expected != Schema || !Matches(expected.Service) || proposal.Operation != Read.Operation
            || proposal.Version != Version || serviceOwnerId != scenario.Access.ServiceOwnerId
            || attempt.Operation.TaskId != scenario.Request.TaskId || attempt.Id == Guid.Empty)
        {
            return Task.FromResult(Failure(OutgoingMessage.Failure.Denied));
        }

        GetInvoiceRequest request = new GetInvoiceRequest(proposal.Key);
        Calls.Add(JsonSerializer.Serialize(new { name = proposal.Operation, arguments = Parse(request.ToJson()) }));
        try
        {
            JsonElement result = Parse(Reply);
            if (result.ValueKind == JsonValueKind.Object
                && (!result.TryGetProperty("isError", out JsonElement error) || error.ValueKind == JsonValueKind.False)
                && result.TryGetProperty("structuredContent", out JsonElement content))
            {
                Invoice invoice = Invoice.FromJson(content.GetRawText());
                if (invoice.Number == request.Number)
                {
                    return Task.FromResult<ToolResult>(new ToolResult.Data<Invoice>(expected, serviceOwnerId, attempt.Id, invoice));
                }
            }
        }
        catch (Exception error) when (error is FormatException or JsonException or InvalidOperationException)
        {
            // discard transport diagnostics
        }

        return Task.FromResult(Failure(OutgoingMessage.Failure.InvalidResponse));
    }
}
