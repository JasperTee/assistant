namespace Assistant.Contracts;

/// <summary>A normalized event. Authentication and permissions travel separately.</summary>
public abstract record IncomingMessage(Guid EventId, Guid ConversationId, DateTimeOffset ReceivedAt)
{
    public sealed record Command(Guid EventId, Guid ConversationId, DateTimeOffset ReceivedAt,
        string Operation, int Version, string Key) : IncomingMessage(EventId, ConversationId, ReceivedAt);

    public sealed record Text(Guid EventId, Guid ConversationId, DateTimeOffset ReceivedAt,
        string Content) : IncomingMessage(EventId, ConversationId, ReceivedAt);

    public sealed override string ToString() => nameof(IncomingMessage);
}
