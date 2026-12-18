namespace Assistant.Domain.Tools;

/// <summary>A registered action on one channel and input kind. Each allowed combination is explicit.</summary>
public sealed record Capability(ActionPolicy Policy, string Channel, string InputKind)
{
    internal bool IsValid => Policy is { IsAllowed: true }
        && !string.IsNullOrWhiteSpace(Channel) && !string.IsNullOrWhiteSpace(InputKind);
}
