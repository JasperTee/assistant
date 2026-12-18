namespace Assistant.Domain.Authorization;

/// <summary>Trusted registration for one versioned operation. A policy change invalidates the grant.</summary>
public sealed record ActionPolicy(string Operation, int Version, RiskLevel Risk)
{
    internal bool IsAllowed => Version > 0 && !string.IsNullOrWhiteSpace(Operation)
        && Risk is RiskLevel.Read or RiskLevel.WriteSelf or RiskLevel.External;
}
