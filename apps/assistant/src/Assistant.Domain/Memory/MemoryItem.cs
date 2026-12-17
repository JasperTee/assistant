namespace Assistant.Domain.Memory;

/// <summary>Only a confirmed revision can be recalled. The application authenticates the owner and resolves evidence.</summary>
public sealed class MemoryItem : ContextSource
{
    private MemoryStatus _status;
    private DateTimeOffset? _confirmedAt;

    public MemoryItem(Guid id, DisclosurePolicy disclosure, ContextKind kind, Guid contentId, Guid evidenceId,
        DateTimeOffset proposedAt, DateTimeOffset expiresAt)
        : base(id, disclosure, kind, contentId, evidenceId, proposedAt, expiresAt)
    {
        if (kind is not (ContextKind.Preference or ContextKind.Decision or ContextKind.ProjectNote))
        {
            throw new AssistantException(AssistantError.InvalidMemory);
        }

        Kind = kind;
    }

    public ContextKind Kind { get; }
    public MemoryStatus Status { get { lock (Gate) { return _status; } } }

    public void Confirm(Guid ownerId, Guid revisionId, DateTimeOffset now)
    {
        lock (Gate)
        {
            CheckRevision(ownerId, revisionId);
            if (_status != MemoryStatus.Proposed || now < RevisedAt || now >= ExpiresAt)
            {
                throw new AssistantException(AssistantError.InvalidMemory);
            }

            _confirmedAt = now;
            _status = MemoryStatus.Confirmed;
        }
    }

    public void Correct(Guid ownerId, Guid revisionId, DisclosurePolicy disclosure, Guid contentId,
        Guid evidenceId, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        lock (Gate)
        {
            CheckRevision(ownerId, revisionId);
            if (now < RevisedAt || now < _confirmedAt || now >= ExpiresAt)
            {
                throw new AssistantException(AssistantError.InvalidMemory);
            }

            Replace(disclosure, Kind, contentId, evidenceId, now, expiresAt);
            _confirmedAt = null;
            _status = MemoryStatus.Proposed;
        }
    }

    public void Forget(Guid ownerId, Guid revisionId)
    {
        lock (Gate)
        {
            CheckRevision(ownerId, revisionId);
            Discard();
            _status = MemoryStatus.Forgotten;
        }
    }

    private protected override bool IsAvailable(DateTimeOffset now) =>
        _status == MemoryStatus.Confirmed && now >= _confirmedAt;

    private void CheckRevision(Guid ownerId, Guid revisionId)
    {
        if (ownerId != OwnerId)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        if (revisionId != RevisionId)
        {
            throw new AssistantException(AssistantError.StaleRevision);
        }
    }
}
