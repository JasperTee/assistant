namespace Assistant.Domain.Reliability;

/// <summary>Logical operation identity shared across attempts for one task step.</summary>
public readonly record struct OperationId(Guid TaskId, Guid StepId);
