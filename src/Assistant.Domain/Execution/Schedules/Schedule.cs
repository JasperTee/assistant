using System.Collections.ObjectModel;

namespace Assistant.Domain.Execution.Schedules;

/// <summary>Holds the approved operations and the next scheduled instant.</summary>
public sealed class Schedule
{
    private readonly Lock _gate = new Lock();

    public Schedule(IReadOnlyList<ExecutionTask> tasks, ScheduleFrequency frequency, DateTimeOffset startsAt, TimeZoneInfo timeZone,
        int interval = 1, DateTimeOffset? endsAt = null)
        : this(Guid.CreateVersion7(), tasks, frequency, startsAt, timeZone, interval, endsAt, startsAt, ScheduleStatus.Active, true)
    {
    }

    /// <summary>Restore stored tasks without copying them into a new occurrence.</summary>
    public static Schedule Restore(Guid id, IReadOnlyList<ExecutionTask> tasks, ScheduleFrequency frequency, DateTimeOffset startsAt,
        TimeZoneInfo timeZone, int interval, DateTimeOffset? endsAt, DateTimeOffset nextRunAt, ScheduleStatus status) =>
        new Schedule(id, tasks, frequency, startsAt, timeZone, interval, endsAt, nextRunAt, status, false);

    private Schedule(Guid id, IReadOnlyList<ExecutionTask> tasks, ScheduleFrequency frequency, DateTimeOffset startsAt,
        TimeZoneInfo timeZone, int interval, DateTimeOffset? endsAt, DateTimeOffset nextRunAt, ScheduleStatus status, bool copy)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(timeZone);
        if (!Enum.IsDefined(status) || (tasks.Count == 0) != (status == ScheduleStatus.Finished)
            || nextRunAt < startsAt
            || tasks.Any(task => task is null) || !Enum.IsDefined(frequency))
        {
            throw new ExecutionException(ExecutionException.InvalidSchedule);
        }

        if (interval <= 0)
        {
            throw new ExecutionException(ExecutionException.InvalidInterval);
        }

        if (endsAt < startsAt)
        {
            throw new ExecutionException(ExecutionException.InvalidScheduleRange);
        }

        if (status != ScheduleStatus.Finished && nextRunAt > endsAt)
        {
            throw new ExecutionException(ExecutionException.InvalidSchedule);
        }

        Id = id;
        Status = status;
        Tasks = copy ? Copy(tasks) : Array.AsReadOnly(tasks.ToArray());
        Frequency = frequency;
        Interval = interval;
        StartsAt = startsAt.ToUniversalTime();
        EndsAt = endsAt?.ToUniversalTime();
        NextRunAt = nextRunAt.ToUniversalTime();
        TimeZone = timeZone;
    }

    public Guid Id { get; }
    public IReadOnlyList<ExecutionTask> Tasks { get; private set; }
    public ScheduleFrequency Frequency { get; }
    public int Interval { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset? EndsAt { get; }
    public DateTimeOffset NextRunAt { get; private set; }
    public TimeZoneInfo TimeZone { get; }
    public ScheduleStatus Status { get; private set; } = ScheduleStatus.Active;

    public void Activate()
    {
        lock (_gate)
        {
            if (Status == ScheduleStatus.Finished)
            {
                throw new ExecutionException(ExecutionException.ScheduleFinished);
            }

            Status = ScheduleStatus.Active;
        }
    }

    public void Deactivate()
    {
        lock (_gate)
        {
            if (Status == ScheduleStatus.Active)
            {
                Status = ScheduleStatus.Paused;
            }
        }
    }

    /// <summary>Check for a due occurrence and release the tasks if the end time has passed.</summary>
    public bool IsDue(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (now > EndsAt)
            {
                Finish();
            }

            return Status == ScheduleStatus.Active && NextRunAt <= now;
        }
    }

    /// <summary>Use the scheduled tasks once or copy them for each recurring occurrence.</summary>
    public IReadOnlyList<ExecutionTask> Advance(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!IsDue(now))
            {
                throw new ExecutionException(ExecutionException.ScheduleNotDue);
            }

            if (Frequency == ScheduleFrequency.Once)
            {
                IReadOnlyList<ExecutionTask> scheduled = Tasks;
                Finish();
                return scheduled;
            }

            IReadOnlyList<ExecutionTask> tasks = Copy(Tasks);
            if (NextRunAt != EndsAt)
            {
                try
                {
                    NextRunAt = NextInstant();
                    if (EndsAt is null || NextRunAt <= EndsAt)
                    {
                        return tasks;
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    // the current occurrence is the last one the calendar can represent
                }
            }

            Finish();
            return tasks;
        }
    }

    private static ReadOnlyCollection<ExecutionTask> Copy(IEnumerable<ExecutionTask> tasks) =>
        Array.AsReadOnly(tasks.Select(task => new ExecutionTask(task.Operation, task.Arguments)).ToArray());

    private void Finish()
    {
        Status = ScheduleStatus.Finished;
        Tasks = Array.Empty<ExecutionTask>();
    }

    private DateTimeOffset NextInstant()
    {
        if (Frequency == ScheduleFrequency.Hourly)
        {
            return NextRunAt.AddHours(Interval);
        }

        // advance the last scheduled local time, independent of worker delays
        DateTime previous = TimeZoneInfo.ConvertTime(NextRunAt, TimeZone).DateTime;
        DateTime local = Frequency switch
        {
            ScheduleFrequency.Daily => previous.AddDays(Interval),
            ScheduleFrequency.Weekly => previous.AddDays(7d * Interval),
            ScheduleFrequency.Monthly => previous.AddMonths(Interval),
            ScheduleFrequency.Yearly => previous.AddYears(Interval),
            _ => throw new ExecutionException(ExecutionException.InvalidSchedule),
        };

        // the pre-gap offset shifts a missing time forward, the larger offset chooses the first repeated time
        TimeSpan offset = TimeZone.IsInvalidTime(local) ? TimeZone.GetUtcOffset(local.AddDays(-1))
            : TimeZone.IsAmbiguousTime(local) ? TimeZone.GetAmbiguousTimeOffsets(local).Max()
            : TimeZone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
