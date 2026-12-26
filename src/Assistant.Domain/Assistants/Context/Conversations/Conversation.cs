namespace Assistant.Domain.Assistants.Context.Conversations;

/// <summary>Messages in the order they were added to a single conversation.</summary>
public sealed class Conversation
{
    private readonly List<Message> _messages = [];

    public Conversation()
    {
        Messages = _messages.AsReadOnly();
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public IReadOnlyList<Message> Messages { get; }

    public Message Append(MessageActor actor, string content, DateTimeOffset createdAt)
    {
        if (!Enum.IsDefined(actor) || string.IsNullOrWhiteSpace(content)
            || (_messages.Count > 0 && createdAt < _messages[^1].CreatedAt))
        {
            throw new AgentException(AgentException.InvalidMessage);
        }

        Message message = new Message(actor, content, createdAt.ToUniversalTime());
        _messages.Add(message);
        return message;
    }
}
