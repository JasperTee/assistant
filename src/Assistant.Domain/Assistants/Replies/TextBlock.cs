namespace Assistant.Domain.Assistants.Replies;

public sealed class TextBlock(Guid id, string content) : AgentReply(id)
{
    public string Content { get; } = content;
}
