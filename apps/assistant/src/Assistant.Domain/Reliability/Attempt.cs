namespace Assistant.Domain.Reliability;

/// <summary>Receipt for one dispatch. Late results must match the current attempt.</summary>
public sealed record Attempt(Guid Id, OperationId Operation, int Number, DateTimeOffset StartedAt);
