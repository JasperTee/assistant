namespace Assistant.Domain.Assistants.Context.Conversations;

/// <summary>Messages in the order they were added to a single conversation.</summary>
public sealed class Conversation
{
    private readonly List<Message> _messages = [];

    public Conversation()
    {
        Messages = _messages.AsReadOnly();
    }

    private Conversation(Guid id) : this() => Id = id;

    /// <summary>Restore the original messages in persisted order.</summary>
    public static Conversation Restore(Guid id, IEnumerable<Message> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        Conversation conversation = new Conversation(id);
        foreach (Message message in messages)
        {
            conversation.Validate(message.Actor, message.Content, message.CreatedAt);
            conversation._messages.Add(message);
        }

        return conversation;
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public IReadOnlyList<Message> Messages { get; }

    public Message Append(MessageActor actor, string content, DateTimeOffset createdAt)
    {
        Validate(actor, content, createdAt);
        Message message = new Message(actor, content, createdAt.ToUniversalTime());
        _messages.Add(message);
        return message;
    }

    private void Validate(MessageActor actor, string content, DateTimeOffset createdAt)
    {
        if (!Enum.IsDefined(actor) || string.IsNullOrWhiteSpace(content)
            || (_messages.Count > 0 && createdAt < _messages[^1].CreatedAt))
        {
            throw new AgentException(AgentException.InvalidMessage);
        }
    }
}
