namespace Assistant.Domain.Execution;

/// <summary>Tracks the next scheduled instant. The application owns the request and dispatch.</summary>
public sealed class Schedule
{
    private bool _finished;

    public Schedule(Guid assistantId, ScheduleFrequency frequency, DateTimeOffset startsAt, TimeZoneInfo timeZone,
        int interval = 1, DateTimeOffset? endsAt = null)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        if (assistantId == Guid.Empty || !Enum.IsDefined(frequency))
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

        AssistantId = assistantId;
        Frequency = frequency;
        Interval = interval;
        StartsAt = startsAt.ToUniversalTime();
        EndsAt = endsAt?.ToUniversalTime();
        NextRunAt = StartsAt;
        TimeZone = timeZone;
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public Guid AssistantId { get; }
    public ScheduleFrequency Frequency { get; }
    public int Interval { get; }
    public DateTimeOffset StartsAt { get; }
    public DateTimeOffset? EndsAt { get; }
    public DateTimeOffset NextRunAt { get; private set; }
    public TimeZoneInfo TimeZone { get; }
    public bool IsActive { get; private set; } = true;

    public void Activate()
    {
        if (_finished)
        {
            throw new AssistantException(AssistantException.ScheduleFinished);
        }

        IsActive = true;
    }

    public void Deactivate() => IsActive = false;

    public bool IsDue(DateTimeOffset now) =>
        IsActive && NextRunAt <= now && (EndsAt is null || now <= EndsAt);

    /// <summary>Consume exactly one due occurrence, even if the worker is late.</summary>
    public void Advance(DateTimeOffset now)
    {
        if (!IsDue(now))
        {
            throw new AssistantException(AssistantException.ScheduleNotDue);
        }

        if (Frequency != ScheduleFrequency.Once && NextRunAt != EndsAt)
        {
            try
            {
                NextRunAt = NextInstant();
                if (EndsAt is null || NextRunAt <= EndsAt)
                {
                    return;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                // the current occurrence is the last one the calendar can represent
            }
        }

        _finished = true;
        Deactivate();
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
