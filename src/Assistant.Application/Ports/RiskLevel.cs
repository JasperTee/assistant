namespace Assistant.Application.Ports;

/// <summary>What a tool may do. The host approves it per tool and the service must declare the same level.</summary>
public enum RiskLevel
{
    Forbidden,
    Read,
    WriteSelf,
    External,
}
