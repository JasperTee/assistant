using Assistant.Contracts;
using Assistant.Domain.Execution;

namespace Assistant.Application.Ports;

/// <summary>Access the registered tools in the authenticated operator's current scope.</summary>
public interface IToolClient
{
    /// <summary>Verify the service, schema and access to the selected data before returning the service-declared risk.</summary>
    /// <exception cref="UnauthorizedAccessException">The service denied access to this request.</exception>
    Task<RiskLevel> GetAuthorizedRiskAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken);

    /// <summary>Return the result on success. Stop on uncertain outcomes without retrying.</summary>
    /// <exception cref="ToolException">The tool reported a definite business rejection with a safe error code.</exception>
    /// <exception cref="UnauthorizedAccessException">The operation is no longer authorized in the checked scope.</exception>
    Task<ToolResult> InvokeAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken);
}
