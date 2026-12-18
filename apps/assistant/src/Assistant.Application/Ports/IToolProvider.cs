namespace Assistant.Application.Ports;

/// <summary>The adapter authenticates the service and verifies the expected schemas at invocation.</summary>
public interface IToolProvider
{
    Task<IReadOnlyList<ToolDefinition.Schema>> ListAsync(string service, CancellationToken cancellationToken);

    Task<ToolResult> InvokeAsync(ToolDefinition.Schema expected, ToolCall proposal, Guid serviceOwnerId,
        Attempt attempt, CancellationToken cancellationToken);
}
