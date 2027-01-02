using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace Assistant.Infrastructure.Mcp;

/// <summary>The host authorizes the exact request, arguments included, in the current operator and landlord scope.</summary>
public sealed class McpToolClient(McpToolCatalog catalog, Func<Guid, ExecutionTask, bool> authorize) : IToolClient
{
    public Task<RiskLevel> GetAuthorizedRiskAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Authorize(assistantId, task));
    }

    public async Task<ToolResult> InvokeAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Authorize(assistantId, task);
        (string service, CallToolResult result) = await catalog.CallAsync(task, cancellationToken);
        if (result.IsError == true && result.Meta?["errorCode"] is JsonValue number && number.TryGetValue(out int code) && code > 0)
        {
            throw new ToolException(service, code, "The service rejected the request.");
        }

        if (result.IsError == true || result.StructuredContent is not JsonElement content)
        {
            throw new InfrastructureException(InfrastructureException.McpUnavailable);
        }

        return new ToolResult(task.Id, content.GetRawText());
    }

    private RiskLevel Authorize(Guid assistantId, ExecutionTask task)
    {
        RiskLevel risk = catalog.Get(task.Operation).Risk;
        try
        {
            // with a repeated key the host could approve one value and the service read the other
            JsonElement.Parse(task.Arguments.GetRawText(), new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException)
        {
            throw new UnauthorizedAccessException();
        }

        return authorize(assistantId, task) ? risk : throw new UnauthorizedAccessException();
    }
}
