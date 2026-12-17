using System.Collections.Frozen;

namespace Assistant.Domain.Context;

/// <summary>Each fragment has its own explicit audiences. Tool access alone never grants disclosure.</summary>
public sealed class DisclosurePolicy
{
    private readonly FrozenSet<ContextScope> _allowed;

    public DisclosurePolicy(Guid ownerId, IEnumerable<ContextScope> audiences)
    {
        ArgumentNullException.ThrowIfNull(audiences);
        OwnerId = ownerId;
        _allowed = audiences.ToFrozenSet();
        if (ownerId == Guid.Empty || _allowed.Any(item => item is not { IsValid: true } || item.OwnerId != ownerId))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }
    }

    public Guid OwnerId { get; }

    public bool Allows(ContextScope? request) => request is not null && _allowed.Contains(request);
}
