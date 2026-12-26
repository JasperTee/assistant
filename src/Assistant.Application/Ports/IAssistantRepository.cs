using Assistant.Domain.Execution;

namespace Assistant.Application.Ports;

public interface IAssistantRepository
{
    /// <summary>Consume a single-use confirmation bound to the current operator, scope and exact request.</summary>
    Task<bool> TryConsumeConfirmationAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken);

    /// <summary>
    /// In one transaction, authorize the assistant against the stored schedule before checking expiry.
    /// Claim the schedule ID and expected UTC instant, call Schedule.Advance and save the schedule and tasks.
    /// Return no tasks for a stale, duplicate or early claim. Persist expiry even when it produces no work.
    /// </summary>
    /// <exception cref="RunnerException">ScheduleDenied for an unknown or unauthorized schedule.</exception>
    Task<IReadOnlyList<ExecutionTask>> ClaimAsync(Guid assistantId, Guid scheduleId,
        DateTimeOffset dueAt, DateTimeOffset now, CancellationToken cancellationToken);
}
