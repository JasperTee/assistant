namespace Assistant.Domain.Context;

/// <summary>The host measures the exact revision, including its formatting overhead, before selection.</summary>
public sealed record ContextCandidate(IContextSource Source, ContextReference Revision, int Tokens, bool Required);
