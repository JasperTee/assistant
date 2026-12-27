namespace Assistant.Domain.Assistants.Context.Conversations;

/// <summary>One turn of conversation. Text must be read explicitly.</summary>
public sealed record Message
{
    internal Message(MessageActor actor, string content, DateTimeOffset createdAt)
    {
        Actor = actor;
        Content = content;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public MessageActor Actor { get; }
    public string Content { get; }
    public DateTimeOffset CreatedAt { get; }

    public override string ToString() => nameof(Message);
}
