using Assistant.Domain.Execution;

namespace Assistant.Domain.Assistants.Replies;

/// <summary>One requested task and, after dispatch, its result or a business error code.</summary>
public sealed class ToolCallBlock(Guid id, ExecutionTask task) : AgentReply(id)
{
    public ExecutionTask Task { get; } = task;
    public ToolResult? Result { get; private init; }
    public int? ErrorCode { get; private init; }

    public ToolCallBlock WithResult(ToolResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.TaskId != Task.Id)
        {
            throw new ArgumentException("The result belongs to another task.", nameof(result));
        }

        return new ToolCallBlock(Id, Task) { Result = result };
    }

    public ToolCallBlock WithError(int code) => new ToolCallBlock(Id, Task) { ErrorCode = code };
}
