using Assistant.Domain.Execution;
using Assistant.Domain.Execution.Schedules;

namespace Assistant.Application.Ports;

public interface IScheduleRepository
{
    Task<Schedule> GetAsync(Guid assistantId, Guid scheduleId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Schedule>> ListAsync(Guid assistantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Schedule>> GetDueSchedulesAsync(Guid assistantId, DateTimeOffset now, CancellationToken cancellationToken);
    Task AddAsync(Guid assistantId, Schedule schedule, CancellationToken cancellationToken);
    /// <summary>Pause or resume a stored schedule without replacing its tasks or advancing it.</summary>
    Task UpdateAsync(Guid assistantId, Schedule schedule, CancellationToken cancellationToken);
    Task DeleteAsync(Guid assistantId, Guid scheduleId, CancellationToken cancellationToken);

    /// <summary>
    /// Authorize against the stored schedule before expiry. Advance one matching occurrence in a transaction.
    /// Commit before handing out tasks. Return no tasks for stale, duplicate, expired or early requests.
    /// </summary>
    /// <exception cref="RunnerException">ScheduleDenied for an unknown or unauthorized schedule.</exception>
    Task<IReadOnlyList<ExecutionTask>> TakeDueTasksAsync(Guid assistantId, Guid scheduleId,
        DateTimeOffset dueAt, DateTimeOffset now, CancellationToken cancellationToken);
}
