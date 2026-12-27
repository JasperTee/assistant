using System.Text.Json;
using Assistant.Contracts;
using Housing.Contracts.V1;

namespace Assistant.Infrastructure.Mcp;

/// <summary>The host authorizes the exact request in the current operator and landlord scope.</summary>
public sealed class McpToolClient(McpToolCatalog catalog, Func<Guid, ExecutionTask, bool> authorize) : IToolClient
{
    public Task<RiskLevel> GetAuthorizedRiskAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Authorize(assistantId, task);
        return Task.FromResult(catalog.Get(task.Operation).Risk);
    }

    public async Task<ToolResult> InvokeAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        GetInvoiceRequest lookup = Authorize(assistantId, task);
        JsonElement result = await catalog.CallAsync(task, cancellationToken);
        if (result.TryGetProperty("isError", out JsonElement error) && error.ValueKind != JsonValueKind.False)
        {
            if (error.ValueKind == JsonValueKind.True && result.TryGetProperty("_meta", out JsonElement meta)
                && meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("errorCode", out JsonElement number)
                && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out int code) && code > 0)
            {
                throw new ToolException("housing", code, "Housing rejected the invoice lookup.");
            }

            throw new InfrastructureException(InfrastructureException.McpUnavailable);
        }

        if (!result.TryGetProperty("structuredContent", out JsonElement content))
        {
            throw new InfrastructureException(InfrastructureException.McpUnavailable);
        }

        try
        {
            Invoice invoice = Invoice.FromJson(content.GetRawText());
            if (!string.Equals(invoice.Number, lookup.Number, StringComparison.Ordinal))
            {
                throw new RunnerException(RunnerException.InvalidToolResult);
            }

            return new ToolResult(task.Id, invoice.ToJson());
        }
        catch (FormatException)
        {
            throw new InfrastructureException(InfrastructureException.McpUnavailable);
        }
    }

    private GetInvoiceRequest Authorize(Guid assistantId, ExecutionTask task)
    {
        if (task.Operation != McpToolCatalog.InvoiceOperation || catalog.Get(task.Operation).Risk != RiskLevel.Read)
        {
            throw new UnauthorizedAccessException();
        }

        try
        {
            GetInvoiceRequest lookup = GetInvoiceRequest.FromJson(task.Arguments.GetRawText());
            return authorize(assistantId, task) ? lookup : throw new UnauthorizedAccessException();
        }
        catch (FormatException)
        {
            throw new UnauthorizedAccessException();
        }
    }
}
