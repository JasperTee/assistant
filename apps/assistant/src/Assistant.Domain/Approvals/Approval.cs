namespace Assistant.Domain.Approvals;

/// <summary>One decision on one exact proposal. The task controls all transitions.</summary>
internal sealed class Approval(ActionBinding binding, DateTimeOffset issuedAt, DateTimeOffset expiresAt)
{
    private DateTimeOffset? _approvedAt;

    public Guid Id { get; } = Guid.CreateVersion7();

    public void CheckPending(Guid id, ActionBinding proposed, DateTimeOffset now)
    {
        if (Id != id || _approvedAt.HasValue || proposed != binding || now < issuedAt || now >= expiresAt)
        {
            throw new AssistantException(AssistantError.InvalidApproval);
        }
    }

    public void Approve(Guid id, ActionBinding proposed, DateTimeOffset now)
    {
        CheckPending(id, proposed, now);
        _approvedAt = now;
    }

    public void RequireApproved(ActionBinding current, DateTimeOffset now)
    {
        if (current != binding || !_approvedAt.HasValue || now < _approvedAt.Value || now >= expiresAt)
        {
            throw new AssistantException(AssistantError.InvalidApproval);
        }
    }
}
