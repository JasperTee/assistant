namespace Assistant.Domain.Conversations;

/// <summary>A transient continuity reference. The host supplies only approved fields or a command name.</summary>
public sealed class Message : ContextSource
{
    internal Message(Guid conversationId, Guid id, DisclosurePolicy disclosure, ContextKind kind, Guid contentId,
        DateTimeOffset receivedAt, DateTimeOffset expiresAt)
        : base(id, disclosure, kind, contentId, id, receivedAt, expiresAt)
    {
        if (kind is not (ContextKind.OwnerTurn or ContextKind.AssistantTurn or ContextKind.OperationName))
        {
            throw new AssistantException(AssistantError.InvalidMessage);
        }

        ConversationId = conversationId;
    }

    public Guid ConversationId { get; }

    private protected override bool IsAvailable(DateTimeOffset now) => true;
}
