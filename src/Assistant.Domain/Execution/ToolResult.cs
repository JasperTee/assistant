namespace Assistant.Domain.Execution;

/// <summary>The result of one successful tool invocation.</summary>
public sealed record ToolResult(Guid TaskId, string Content)
{
    public override string ToString() => nameof(ToolResult);
}
