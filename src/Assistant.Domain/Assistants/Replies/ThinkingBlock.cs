namespace Assistant.Domain.Assistants.Replies;

/// <summary>A provider-approved summary for this turn, excluding private reasoning and replay tokens.</summary>
public sealed class ThinkingBlock(Guid id, string content) : AgentReply(id)
{
    public string Content { get; } = content;
}
