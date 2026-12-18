namespace Assistant.Domain.Conversations;

/// <summary>Owner-scoped sliding window for one conversation, bounded by the legacy continuity ceiling.</summary>
public sealed class Conversation
{
    private const int MaximumMessages = 20;
    private static readonly TimeSpan MaximumAge = TimeSpan.FromHours(24);
    private readonly Lock _gate = new Lock();
    private readonly Queue<Message> _messages = new Queue<Message>();
    private readonly int _capacity;
    private readonly TimeSpan _lifetime;
    private bool _closed;
    private DateTimeOffset? _lastReceivedAt;

    public Conversation(Guid id, Guid ownerId, int capacity, TimeSpan lifetime)
    {
        if (id == Guid.Empty || ownerId == Guid.Empty || capacity is < 1 or > MaximumMessages
            || lifetime <= TimeSpan.Zero || lifetime > MaximumAge)
        {
            throw new AssistantException(AssistantError.InvalidContext);
        }

        Id = id;
        OwnerId = ownerId;
        _capacity = capacity;
        _lifetime = lifetime;
    }

    public Guid Id { get; }
    public Guid OwnerId { get; }
    public bool IsClosed { get { lock (_gate) { return _closed; } } }

    public void Append(Guid conversationId, Guid messageId, DisclosurePolicy disclosure, ContextKind kind,
        Guid contentId, DateTimeOffset receivedAt)
    {
        ArgumentNullException.ThrowIfNull(disclosure);
        if (conversationId != Id || disclosure.OwnerId != OwnerId)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        lock (_gate)
        {
            if (_closed || receivedAt < _lastReceivedAt
                || _messages.Any(message => message.Id == messageId && receivedAt < message.ExpiresAt))
            {
                throw new AssistantException(AssistantError.InvalidMessage);
            }

            Message next = new Message(Id, messageId, disclosure, kind, contentId, receivedAt, receivedAt + _lifetime);
            Expire(receivedAt);
            if (_messages.Count == _capacity)
            {
                _messages.Dequeue().Discard();
            }

            _messages.Enqueue(next);
            _lastReceivedAt = receivedAt;
        }
    }

    public IReadOnlyList<Message> Recent(ContextScope audience, DateTimeOffset now)
    {
        if (audience is null || audience.OwnerId != OwnerId)
        {
            return [];
        }

        lock (_gate)
        {
            Expire(now);
            return _messages.Where(message => message.Resolve(audience, now) is not null).ToArray();
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            while (_messages.TryDequeue(out Message? item))
            {
                item.Discard();
            }
        }
    }

    private void Expire(DateTimeOffset now)
    {
        while (_messages.TryPeek(out Message? item) && now >= item.ExpiresAt)
        {
            _messages.Dequeue().Discard();
        }
    }
}
