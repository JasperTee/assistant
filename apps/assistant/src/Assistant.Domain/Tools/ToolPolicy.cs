namespace Assistant.Domain.Tools;

/// <summary>Limits discovery. ExecutionTask rechecks current authority and approval at dispatch.</summary>
public sealed class ToolPolicy
{
    private readonly AgentRole _role;
    private readonly ContextScope _audience;
    private readonly string _channel;
    private readonly string _inputKind;

    public ToolPolicy(AgentRole role, ContextScope audience, string channel, string inputKind)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (audience is not { IsValid: true } || role.Name != audience.Role
            || string.IsNullOrWhiteSpace(channel) || string.IsNullOrWhiteSpace(inputKind))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        _role = role;
        _audience = audience;
        _channel = channel;
        _inputKind = inputKind;
    }

    public bool CanDiscover(ActionPolicy registered, ActionScope current, DisclosurePolicy schemaDisclosure)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(schemaDisclosure);
        return current.OwnerId == _audience.OwnerId
            && schemaDisclosure.Allows(_audience)
            && current.Allows(registered)
            && _role.Supports(new Capability(registered, _channel, _inputKind));
    }
}
