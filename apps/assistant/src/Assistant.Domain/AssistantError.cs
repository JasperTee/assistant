namespace Assistant.Domain;

/// <summary>A stable rule number and a description safe to report without user content.</summary>
public sealed record AssistantError(int Code, string Explanation);
