namespace Assistant.Application.Tools;

/// <summary>Correlate the adapter's validated response to this exact dispatch.</summary>
public abstract record ToolResult(ToolDefinition.Schema Schema, Guid ServiceOwnerId, Guid AttemptId)
{
    public sealed record Data<T>(ToolDefinition.Schema Schema, Guid ServiceOwnerId, Guid AttemptId, T Value)
        : ToolResult(Schema, ServiceOwnerId, AttemptId);

    public sealed record Failure(ToolDefinition.Schema Schema, Guid ServiceOwnerId, Guid AttemptId,
        OutgoingMessage.Failed Error) : ToolResult(Schema, ServiceOwnerId, AttemptId);

    public sealed override string ToString() => nameof(ToolResult);
}
