namespace Assistant.Domain.Execution;

/// <summary>Read-only progress for a repeated request. Does not authorize a new dispatch.</summary>
public sealed record StepSnapshot(OperationId Operation, StepStatus Status, Attempt? LatestAttempt, DateTimeOffset? RetryAt);
