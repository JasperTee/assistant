namespace Assistant.Application.Ports;

/// <summary>Reserve task and monthly capacity atomically. Settle or flag each invocation idempotently.</summary>
public interface IUsageLedger
{
    Task<bool> ReserveAsync(Guid ownerId, Guid taskId, Guid invocationId, ResourceUsage maximum, CancellationToken cancellationToken);
    Task SettleAsync(Guid invocationId, ResourceUsage measured, CancellationToken cancellationToken);
    Task MarkUnknownAsync(Guid invocationId, CancellationToken cancellationToken);
}
