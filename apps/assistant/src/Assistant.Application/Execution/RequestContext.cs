namespace Assistant.Application.Execution;

/// <summary>Created by the authenticated host for one event. Never deserialize from user input.</summary>
public sealed record RequestContext(Guid PrincipalId, Guid ConversationId, Guid TaskId, string Channel,
    string ChannelInstance, ContextScope Delivery, DateTimeOffset Deadline, ResourceUsage Capacity)
{
    /// <summary>One authorized service binding. The resolver changes RevisionId whenever access changes.</summary>
    public sealed record Access(Guid RevisionId, Guid PrincipalId, Guid ConversationId, string Channel,
        string ChannelInstance, string Service, Guid ServiceOwnerId, ActionScope Grants,
        DisclosurePolicy ModelAccess, DisclosurePolicy ResultAccess)
    {
        public override string ToString() => nameof(Access);
    }

    internal void CheckTime(TimeProvider clock, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (clock.GetUtcNow() >= Deadline)
        {
            throw new AssistantException(AssistantError.DeadlineReached);
        }
    }

    internal void Require(Access? access, Access? original = null)
    {
        if (access is null || access.RevisionId == Guid.Empty || access.PrincipalId != PrincipalId
            || access.ConversationId != ConversationId || access.Channel != Channel || access.ChannelInstance != ChannelInstance
            || access.Grants.OwnerId != Delivery.OwnerId || !access.ResultAccess.Allows(Delivery)
            || access.ServiceOwnerId == Guid.Empty || string.IsNullOrWhiteSpace(access.Service)
            || (original is not null && (original.RevisionId != access.RevisionId
                || original.ServiceOwnerId != access.ServiceOwnerId || original.Service != access.Service)))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }
    }

    public override string ToString() => nameof(RequestContext);
}
