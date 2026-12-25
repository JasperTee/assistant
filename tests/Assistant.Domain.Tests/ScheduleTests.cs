using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

using PersonalAssistant = Assistants.Assistant;

public class ScheduleTests
{
    private static readonly DateTimeOffset First = new DateTimeOffset(2026, 1, 31, 8, 0, 0, TimeSpan.FromHours(7));
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", First.Offset, "test", "test");

    private readonly PersonalAssistant _assistant = new PersonalAssistant("Home", "Read.", ["housing.invoice.get"]);

    private static ExecutionTask Template()
    {
        ExecutionTask task = new ExecutionTask();
        task.AddStep("housing.invoice.get");
        return task;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AddSchedule_NonPositiveInterval_RejectsSchedule(int interval)
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidInterval,
            () => _ = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, First, Zone, interval));
    }

    [Fact]
    public void AddSchedule_EndBeforeStart_RejectsSchedule()
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidScheduleRange,
            () => _ = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, First, Zone,
                endsAt: First.ToUniversalTime().AddTicks(-1)));
    }

    [Fact]
    public void StartScheduledTask_EverySevenDays_StopsBeforeTheFirstFebruaryRun()
    {
        DateTimeOffset start = new DateTimeOffset(2027, 1, 13, 8, 0, 0, First.Offset);
        DateTimeOffset end = new DateTimeOffset(2027, 1, 31, 23, 59, 0, First.Offset);
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, start, Zone, interval: 7, endsAt: end);
        ExecutionTask template = Assert.IsType<ExecutionTask>(schedule.Task);

        Assert.Equal(7, schedule.Interval);
        Assert.Equal(start, schedule.StartsAt);
        Assert.Equal(end, schedule.EndsAt);
        Assert.Equal(TimeSpan.Zero, schedule.StartsAt.Offset);
        Assert.Equal(TimeSpan.Zero, schedule.EndsAt!.Value.Offset);
        Assert.Equal(start, schedule.NextRunAt);
        _assistant.StartScheduledTask(schedule, start);
        Assert.Equal(start.AddDays(7), schedule.NextRunAt);
        _assistant.StartScheduledTask(schedule, start.AddDays(7));
        Assert.Equal(start.AddDays(14), schedule.NextRunAt);
        Assert.Same(template, schedule.Task);
        ExecutionTask last = _assistant.StartScheduledTask(schedule, start.AddDays(14));

        Assert.Equal(start, schedule.StartsAt);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Null(schedule.Task);
        Assert.NotSame(template, last);
        Assert.Equal("housing.invoice.get", Assert.Single(last.Steps).Operation);
        Assert.False(schedule.IsDue(start.AddDays(21)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
    }

    [Fact]
    public void StartScheduledTask_ExactlyAtEnd_AllowsTheLastRun()
    {
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, First, Zone,
            endsAt: First.AddDays(1).ToUniversalTime());

        _assistant.StartScheduledTask(schedule, First);
        Assert.True(schedule.IsDue(First.AddDays(1)));
        ExecutionTask last = _assistant.StartScheduledTask(schedule, First.AddDays(1));

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Null(schedule.Task);
        Assert.False(Assert.Single(last.Steps).IsCompleted);
    }

    [Fact]
    public void Deactivate_FinishedSchedule_CannotMakeItResumable()
    {
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Once, First, Zone);
        _assistant.StartScheduledTask(schedule, First);

        schedule.Deactivate();

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
        Assert.False(schedule.IsDue(First));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => _assistant.StartScheduledTask(schedule, First));
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 1)]
    [InlineData(ScheduleFrequency.Daily, 1)]
    [InlineData(ScheduleFrequency.Weekly, 1)]
    [InlineData(ScheduleFrequency.Monthly, 1)]
    [InlineData(ScheduleFrequency.Yearly, 1)]
    [InlineData(ScheduleFrequency.Monthly, int.MaxValue)]
    public void StartScheduledTask_NextRunOutOfRange_FinishesAfterLastOccurrence(ScheduleFrequency frequency, int interval)
    {
        DateTimeOffset last = new DateTimeOffset(9999, 12, 31, 23, 0, 0, TimeSpan.Zero);
        Schedule schedule = _assistant.AddSchedule(Template(), frequency, last, TimeZoneInfo.Utc, interval);

        _assistant.StartScheduledTask(schedule, last);

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Null(schedule.Task);
        Assert.Equal(last, schedule.NextRunAt);
        Assert.False(schedule.IsDue(DateTimeOffset.MaxValue));
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => _assistant.StartScheduledTask(schedule, last));
    }

    [Theory]
    [InlineData(ScheduleFrequency.Once)]
    [InlineData(ScheduleFrequency.Daily)]
    public void IsDue_WorkerArrivesAfterEnd_ClearsExpiredTaskWithoutRunningIt(ScheduleFrequency frequency)
    {
        Schedule schedule = _assistant.AddSchedule(Template(), frequency, First, Zone, endsAt: First);

        Assert.True(schedule.IsDue(First));
        Assert.False(schedule.IsDue(First.AddTicks(1)));

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Null(schedule.Task);
        Assert.False(schedule.IsDue(First));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => _assistant.StartScheduledTask(schedule, First.AddTicks(1)));
    }

    [Fact]
    public void IsDue_PausedSchedulePastEnd_ReleasesTaskAndCannotResume()
    {
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, First, Zone, endsAt: First);
        schedule.Deactivate();

        Assert.False(schedule.IsDue(First));
        Assert.NotNull(schedule.Task);
        Assert.False(schedule.IsDue(First.AddTicks(1)));

        Assert.Null(schedule.Task);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 3, 3)]
    [InlineData(ScheduleFrequency.Weekly, 2, 336)]
    [InlineData(ScheduleFrequency.Monthly, 2, 1416)]
    [InlineData(ScheduleFrequency.Yearly, 2, 17520)]
    public void StartScheduledTask_CustomInterval_UsesTheSelectedUnit(ScheduleFrequency frequency, int interval, int hours)
    {
        Schedule schedule = _assistant.AddSchedule(Template(), frequency, First, Zone, interval);

        _assistant.StartScheduledTask(schedule, First);

        Assert.Equal(First.AddHours(hours), schedule.NextRunAt);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
    }

    [Fact]
    public void StartScheduledTask_Once_RequiresActiveDueScheduleAndConsumesItOnce()
    {
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Once, First, Zone);

        Assert.Equal(7, schedule.Id.Version);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.Same(schedule, Assert.Single(_assistant.Schedules));
        ExecutionTask scheduled = Assert.IsType<ExecutionTask>(schedule.Task);
        Assert.Equal("housing.invoice.get", Assert.Single(scheduled.Steps).Operation);
        Assert.Same(Zone, schedule.TimeZone);
        Assert.Equal(1, schedule.Interval);
        Assert.Null(schedule.EndsAt);
        Assert.Equal(First, schedule.NextRunAt);
        Assert.Equal(TimeSpan.Zero, schedule.NextRunAt.Offset);
        Assert.False(schedule.IsDue(First.AddTicks(-1)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => _assistant.StartScheduledTask(schedule, First.AddTicks(-1)));
        schedule.Deactivate();
        Assert.Equal(ScheduleStatus.Paused, schedule.Status);
        Assert.False(schedule.IsDue(First));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => _assistant.StartScheduledTask(schedule, First));
        Assert.Equal(First, schedule.NextRunAt);
        Assert.Same(scheduled, schedule.Task);
        Assert.False(Assert.Single(scheduled.Steps).IsCompleted);
        schedule.Activate();
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.True(schedule.IsDue(First));
        ExecutionTask started = _assistant.StartScheduledTask(schedule, First);

        Assert.Same(scheduled, started);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.False(schedule.IsDue(First.AddDays(1)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => _assistant.StartScheduledTask(schedule, First));
        Assert.Null(schedule.Task);
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 1)]
    [InlineData(ScheduleFrequency.Daily, 24)]
    [InlineData(ScheduleFrequency.Weekly, 168)]
    public void StartScheduledTask_LateWorker_AdvancesOneScheduledInterval(ScheduleFrequency frequency, int hours)
    {
        Schedule schedule = _assistant.AddSchedule(Template(), frequency, First, Zone);

        _assistant.StartScheduledTask(schedule, First.AddDays(15));

        Assert.Equal(First.AddHours(hours), schedule.NextRunAt);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.True(schedule.IsDue(First.AddDays(15)));
    }

    [Fact]
    public void StartScheduledTask_Monthly_UsesLastScheduledDayAfterShortMonth()
    {
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Monthly, First.ToUniversalTime(), Zone);

        _assistant.StartScheduledTask(schedule, First);
        Assert.Equal(First.AddMonths(1), schedule.NextRunAt);
        _assistant.StartScheduledTask(schedule, schedule.NextRunAt);

        Assert.Equal(First.AddMonths(1).AddMonths(1), schedule.NextRunAt);
    }

    [Fact]
    public void StartScheduledTask_Yearly_UsesLastScheduledDayAfterLeapDay()
    {
        DateTimeOffset leap = new DateTimeOffset(2024, 2, 29, 0, 15, 0, First.Offset);
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Yearly, leap, Zone);

        DateTimeOffset expected = leap;
        for (int year = 1; year <= 4; year++)
        {
            _assistant.StartScheduledTask(schedule, schedule.NextRunAt);
            expected = expected.AddYears(1);
            Assert.Equal(expected, schedule.NextRunAt);
        }
    }

    [Fact]
    public void StartScheduledTask_DailyAcrossClockChange_KeepsLocalHour()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 3, 7, 8, 0, 0, TimeSpan.FromHours(-5));
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, morning, zone);

        _assistant.StartScheduledTask(schedule, morning);

        Assert.Equal(morning.AddHours(23), schedule.NextRunAt);
    }

    [Fact]
    public void StartScheduledTask_NonexistentLocalTime_UsesShiftedTimeForSubsequentRuns()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 3, 7, 2, 30, 0, TimeSpan.FromHours(-5));
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, morning, zone);

        _assistant.StartScheduledTask(schedule, morning);
        Assert.Equal(morning.AddHours(24), schedule.NextRunAt);
        _assistant.StartScheduledTask(schedule, schedule.NextRunAt);

        Assert.Equal(morning.AddHours(48), schedule.NextRunAt);
    }

    [Fact]
    public void StartScheduledTask_RepeatedLocalHour_UsesTheEarlierInstantOnce()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 10, 31, 1, 30, 0, TimeSpan.FromHours(-4));
        Schedule schedule = _assistant.AddSchedule(Template(), ScheduleFrequency.Daily, morning, zone);

        _assistant.StartScheduledTask(schedule, morning);
        Assert.Equal(morning.AddHours(24), schedule.NextRunAt);
        _assistant.StartScheduledTask(schedule, schedule.NextRunAt);

        Assert.Equal(morning.AddHours(49), schedule.NextRunAt);
    }

    [Fact]
    public void AddSchedule_EmptyTaskOrUnknownFrequency_LeavesSchedulesEmpty()
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidSchedule,
            () => _ = _assistant.AddSchedule(new ExecutionTask(), ScheduleFrequency.Once, First, Zone));
        Expect.Rule<AssistantException>(AssistantException.InvalidSchedule,
            () => _ = _assistant.AddSchedule(Template(), (ScheduleFrequency)99, First, Zone));
        Assert.Throws<ArgumentNullException>(() => _assistant.AddSchedule(null!, ScheduleFrequency.Once, First, Zone));

        Assert.Empty(_assistant.Schedules);
    }
}
