namespace Assistant.Domain.Execution;

/// <summary>Holds the approved operations and the next scheduled instant.</summary>
public sealed class Schedule
{
    internal Schedule(ExecutionTask task, ScheduleFrequency frequency, DateTimeOffset startsAt, TimeZoneInfo timeZone,
        int interval = 1, DateTimeOffset? endsAt = null)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(timeZone);
        if (task.Steps.Count == 0 || !Enum.IsDefined(frequency))
        {
            throw new AssistantException(AssistantException.InvalidSchedule);
        }

        if (interval <= 0)
        {
            throw new AssistantException(AssistantException.InvalidInterval);
        }

        if (endsAt < startsAt)
        {
            throw new AssistantException(AssistantException.InvalidScheduleRange);
        }

        Task = new ExecutionTask(task);
        Frequency = frequency;
        Interval = interval;
        StartsAt = startsAt.ToUniversalTime();
        EndsAt = endsAt?.ToUniversalTime();
        NextRunAt = StartsAt;
        TimeZone = timeZone;
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public ExecutionTask? Task { get; private set; }
    public ScheduleFrequency Frequency { get; }
    public int Interval { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset? EndsAt { get; }
    public DateTimeOffset NextRunAt { get; private set; }
    public TimeZoneInfo TimeZone { get; }
    public ScheduleStatus Status { get; private set; } = ScheduleStatus.Active;

    public void Activate()
    {
        if (Status == ScheduleStatus.Finished)
        {
            throw new AssistantException(AssistantException.ScheduleFinished);
        }

        Status = ScheduleStatus.Active;
    }

    public void Deactivate()
    {
        if (Status == ScheduleStatus.Active)
        {
            Status = ScheduleStatus.Paused;
        }
    }

    /// <summary>Check for a due occurrence and release the task if the end time has passed.</summary>
    public bool IsDue(DateTimeOffset now)
    {
        if (now > EndsAt)
        {
            Finish();
        }

        return Status == ScheduleStatus.Active && NextRunAt <= now;
    }

    /// <summary>Use the scheduled task once or copy its operations for each recurring occurrence.</summary>
    internal ExecutionTask Advance(DateTimeOffset now)
    {
        if (!IsDue(now) || Task is not ExecutionTask scheduled)
        {
            throw new AssistantException(AssistantException.ScheduleNotDue);
        }

        if (Frequency == ScheduleFrequency.Once)
        {
            Finish();
            return scheduled;
        }

        ExecutionTask task = new ExecutionTask(scheduled);
        if (NextRunAt != EndsAt)
        {
            try
            {
                NextRunAt = NextInstant();
                if (EndsAt is null || NextRunAt <= EndsAt)
                {
                    return task;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                // the current occurrence is the last one the calendar can represent
            }
        }

        Finish();
        return task;
    }

    private void Finish()
    {
        Status = ScheduleStatus.Finished;
        Task = null;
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
            _ => throw new AssistantException(AssistantException.InvalidSchedule),
        };

        // the pre-gap offset shifts a missing time forward, the larger offset chooses the first repeated time
        TimeSpan offset = TimeZone.IsInvalidTime(local) ? TimeZone.GetUtcOffset(local.AddDays(-1))
            : TimeZone.IsAmbiguousTime(local) ? TimeZone.GetAmbiguousTimeOffsets(local).Max()
            : TimeZone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
