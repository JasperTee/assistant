using Assistant.Domain.Execution.Schedules;
using Assistant.Infrastructure.Database;
using static Assistant.Infrastructure.Database.AssistantDbContext;

namespace Assistant.Infrastructure.Repositories;

public sealed class PostgresScheduleRepository(AssistantDbContext db) : IScheduleRepository
{
    public Task<Schedule> GetAsync(Guid assistantId, Guid scheduleId, CancellationToken cancellationToken) =>
        db.RunAsync(() => LoadAsync(assistantId, scheduleId, false, cancellationToken), false, cancellationToken);

    public Task<IReadOnlyList<Schedule>> ListAsync(Guid assistantId, CancellationToken cancellationToken) =>
        QueryAsync(db.Schedules.Where(s => s.AssistantId == assistantId), cancellationToken);

    public Task<IReadOnlyList<Schedule>> GetDueSchedulesAsync(Guid assistantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset utc = StoredInstant(now);
        return QueryAsync(db.Schedules.Where(s => s.AssistantId == assistantId && s.Status != ScheduleStatus.Finished
            && (s.EndsAt < utc || (s.Status == ScheduleStatus.Active && s.NextRunAt <= utc))), cancellationToken);
    }

    public Task AddAsync(Guid assistantId, Schedule schedule, CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            if (!await db.Assistants.AnyAsync(a => a.Id == assistantId, cancellationToken))
            {
                throw new RunnerException(RunnerException.ScheduleDenied);
            }

            db.Schedules.Add(new ScheduleRow(schedule.Id, assistantId, schedule.Frequency, schedule.Interval, schedule.StartsAt,
                schedule.EndsAt, schedule.NextRunAt, schedule.TimeZone.Id, schedule.Status));
            db.Append("ScheduleId", schedule.Id, schedule.Tasks);
        }, cancellationToken);

    public Task UpdateAsync(Guid assistantId, Schedule schedule, CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            Schedule stored = await LoadAsync(assistantId, schedule.Id, true, cancellationToken);
            if (schedule.Status == ScheduleStatus.Paused)
            {
                stored.Deactivate();
            }
            else if (schedule.Status == ScheduleStatus.Active)
            {
                stored.Activate();
            }
            else
            {
                throw new ExecutionException(ExecutionException.ScheduleFinished);
            }

            await PersistAsync(stored, cancellationToken);
        }, cancellationToken);

    public Task DeleteAsync(Guid assistantId, Guid scheduleId, CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            int count = await db.Schedules.Where(s => s.AssistantId == assistantId && s.Id == scheduleId)
                .ExecuteDeleteAsync(cancellationToken);
            if (count == 0)
            {
                throw new RunnerException(RunnerException.ScheduleDenied);
            }
        }, cancellationToken);

    public Task<IReadOnlyList<ExecutionTask>> TakeDueTasksAsync(Guid assistantId, Guid scheduleId,
        DateTimeOffset dueAt, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.RunAsync<IReadOnlyList<ExecutionTask>>(async () =>
        {
            Schedule schedule = await LoadAsync(assistantId, scheduleId, true, cancellationToken);
            if (schedule.NextRunAt != StoredInstant(dueAt) || schedule.Status == ScheduleStatus.Finished)
            {
                return [];
            }

            DateTimeOffset utc = StoredInstant(now);
            IReadOnlyList<ExecutionTask> tasks = schedule.IsDue(utc) ? schedule.Advance(utc) : [];
            if (tasks.Count > 0 || schedule.Status == ScheduleStatus.Finished)
            {
                await PersistAsync(schedule, cancellationToken);
            }

            return tasks;
        }, true, cancellationToken);

    private async Task PersistAsync(Schedule schedule, CancellationToken cancellationToken)
    {
        await db.Schedules.Where(s => s.Id == schedule.Id).ExecuteUpdateAsync(setters => setters
            .SetProperty(s => s.Status, schedule.Status).SetProperty(s => s.NextRunAt, schedule.NextRunAt), cancellationToken);
        if (schedule.Status == ScheduleStatus.Finished)
        {
            await db.Set<ExecutionTask>().Where(t => EF.Property<Guid>(t, "ScheduleId") == schedule.Id).ExecuteDeleteAsync(cancellationToken);
        }
    }

    private Task<IReadOnlyList<Schedule>> QueryAsync(IQueryable<ScheduleRow> query, CancellationToken cancellationToken) =>
        db.RunAsync<IReadOnlyList<Schedule>>(async () =>
        {
            List<Schedule> schedules = [];
            foreach (ScheduleRow row in await query.AsNoTracking().OrderBy(s => s.NextRunAt).ThenBy(s => s.Id).ToListAsync(cancellationToken))
            {
                schedules.Add(await RestoreAsync(row, cancellationToken));
            }

            return schedules.AsReadOnly();
        }, false, cancellationToken);

    private async Task<Schedule> LoadAsync(Guid assistantId, Guid scheduleId, bool forUpdate, CancellationToken cancellationToken)
    {
        IQueryable<ScheduleRow> query = forUpdate
            ? db.Schedules.FromSql($"SELECT * FROM schedules WHERE assistant_id = {assistantId} AND id = {scheduleId} FOR UPDATE")
            : db.Schedules.Where(s => s.AssistantId == assistantId && s.Id == scheduleId);
        ScheduleRow row = await query.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
            ?? throw new RunnerException(RunnerException.ScheduleDenied);
        return await RestoreAsync(row, cancellationToken);
    }

    private async Task<Schedule> RestoreAsync(ScheduleRow row, CancellationToken cancellationToken)
    {
        ExecutionTask[] tasks = await db.Children<ExecutionTask>("ScheduleId", row.Id).ToArrayAsync(cancellationToken);
        return Schedule.Restore(row.Id, tasks, row.Frequency, row.StartsAt, TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone),
            row.Interval, row.EndsAt, row.NextRunAt, row.Status);
    }
}
