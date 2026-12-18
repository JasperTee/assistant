using System.Collections.Frozen;

namespace Assistant.Domain.Authorization;

/// <summary>Snapshot of registered operations authorized for a single owner by the trusted host.</summary>
public sealed class ActionScope
{
    private readonly FrozenDictionary<string, ActionPolicy> _grants;

    public ActionScope(Guid ownerId, IEnumerable<ActionPolicy> grants)
    {
        ArgumentNullException.ThrowIfNull(grants);
        if (ownerId == Guid.Empty)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        OwnerId = ownerId;
        Dictionary<string, ActionPolicy> known = new Dictionary<string, ActionPolicy>(StringComparer.Ordinal);
        foreach (ActionPolicy policy in grants)
        {
            if (policy is null || string.IsNullOrWhiteSpace(policy.Operation) || policy.Version <= 0
                || !known.TryAdd(policy.Operation, policy))
            {
                throw new AssistantException(AssistantError.AccessDenied);
            }
        }

        _grants = known.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public Guid OwnerId { get; }

    internal bool Allows(ActionPolicy? policy) =>
        policy is { IsAllowed: true }
        && _grants.TryGetValue(policy.Operation, out ActionPolicy? granted) && granted == policy;

    internal ActionPolicy Require(string operation)
    {
        if (!_grants.TryGetValue(operation, out ActionPolicy? policy) || !policy.IsAllowed)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        return policy;
    }
}
