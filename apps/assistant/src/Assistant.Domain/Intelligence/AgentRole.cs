using System.Collections.Frozen;

namespace Assistant.Domain.Intelligence;

/// <summary>Trusted ceiling on capabilities for one logical role, independent of the underlying model.</summary>
public sealed class AgentRole
{
    private readonly FrozenSet<Capability> _capabilities;

    public AgentRole(string name, IEnumerable<Capability> capabilities)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(capabilities);
        Name = name;
        _capabilities = capabilities.ToFrozenSet();
        if (_capabilities.Any(item => item is not { IsValid: true }))
        {
            throw new AssistantException(AssistantError.InvalidCapability);
        }
    }

    public string Name { get; }

    internal bool Supports(Capability capability) => _capabilities.Contains(capability);
}
