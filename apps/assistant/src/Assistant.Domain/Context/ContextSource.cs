namespace Assistant.Domain.Context;

/// <summary>Enforces owner, audience and lifetime checks before a source can contribute to context.</summary>
public abstract class ContextSource : IContextSource
{
    private ContextReference? _reference;
    private DisclosurePolicy _disclosure;
    private DateTimeOffset _revisedAt;
    private DateTimeOffset _expiresAt;

    private protected ContextSource(Guid id, DisclosurePolicy disclosure, ContextKind kind, Guid contentId,
        Guid evidenceId, DateTimeOffset createdAt, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(disclosure);
        if (id == Guid.Empty)
        {
            throw new AssistantException(AssistantError.InvalidContext);
        }

        Id = id;
        OwnerId = disclosure.OwnerId;
        _disclosure = disclosure;
        Replace(disclosure, kind, contentId, evidenceId, createdAt, expiresAt);
    }

    private protected Lock Gate { get; } = new Lock();

    public Guid Id { get; }
    public Guid OwnerId { get; }
    public Guid? RevisionId { get { lock (Gate) { return _reference?.RevisionId; } } }
    public DateTimeOffset RevisedAt { get { lock (Gate) { return _revisedAt; } } }
    public DateTimeOffset ExpiresAt { get { lock (Gate) { return _expiresAt; } } }

    public ContextReference? Resolve(ContextScope audience, DateTimeOffset now)
    {
        lock (Gate)
        {
            return now >= _revisedAt && now < _expiresAt && _disclosure.Allows(audience) && IsAvailable(now)
                ? _reference : null;
        }
    }

    private protected abstract bool IsAvailable(DateTimeOffset now);

    private protected void Replace(DisclosurePolicy disclosure, ContextKind kind, Guid contentId,
        Guid evidenceId, DateTimeOffset revisedAt, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(disclosure);
        if (disclosure.OwnerId != OwnerId)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        if (contentId == Guid.Empty || evidenceId == Guid.Empty || revisedAt >= expiresAt || !Enum.IsDefined(kind))
        {
            throw new AssistantException(AssistantError.InvalidContext);
        }

        _reference = new ContextReference(Id, Guid.CreateVersion7(), contentId, evidenceId, kind);
        _disclosure = disclosure;
        _revisedAt = revisedAt;
        _expiresAt = expiresAt;
    }

    internal void Discard()
    {
        lock (Gate)
        {
            _reference = null;
        }
    }
}
