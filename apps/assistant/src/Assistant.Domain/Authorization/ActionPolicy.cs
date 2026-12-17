namespace Assistant.Domain.Authorization;

/// <summary>Trusted registration for one versioned operation. A policy change invalidates the grant.</summary>
public sealed record ActionPolicy(string Operation, int Version, RiskLevel Risk);
