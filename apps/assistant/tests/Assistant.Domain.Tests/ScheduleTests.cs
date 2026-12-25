using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

public class ScheduleTests
{
    private static readonly DateTimeOffset First = new DateTimeOffset(2026, 1, 31, 8, 0, 0, TimeSpan.FromHours(7));
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", First.Offset, "test", "test");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositiveInterval_RejectsSchedule(int interval)
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidInterval,
            () => _ = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, First, Zone, interval));
    }

    [Fact]
    public void Create_EndBeforeStart_RejectsSchedule()
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidScheduleRange,
            () => _ = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, First, Zone,
                endsAt: First.ToUniversalTime().AddTicks(-1)));
    }

    [Fact]
    public void Advance_EverySevenDays_StopsBeforeTheFirstFebruaryRun()
    {
        DateTimeOffset start = new DateTimeOffset(2027, 1, 13, 8, 0, 0, First.Offset);
        DateTimeOffset end = new DateTimeOffset(2027, 1, 31, 23, 59, 0, First.Offset);
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, start, Zone, interval: 7, endsAt: end);

        Assert.Equal(7, schedule.Interval);
        Assert.Equal(start, schedule.StartsAt);
        Assert.Equal(end, schedule.EndsAt);
        Assert.Equal(TimeSpan.Zero, schedule.StartsAt.Offset);
        Assert.Equal(TimeSpan.Zero, schedule.EndsAt!.Value.Offset);
        Assert.Equal(start, schedule.NextRunAt);
        schedule.Advance(start);
        Assert.Equal(start.AddDays(7), schedule.NextRunAt);
        schedule.Advance(start.AddDays(7));
        Assert.Equal(start.AddDays(14), schedule.NextRunAt);
        schedule.Advance(start.AddDays(14));

        Assert.Equal(start, schedule.StartsAt);
        Assert.False(schedule.IsActive);
        Assert.False(schedule.IsDue(start.AddDays(21)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
    }

    [Fact]
    public void Advance_ExactlyAtEnd_AllowsTheLastRun()
    {
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, First, Zone,
            endsAt: First.AddDays(1).ToUniversalTime());

        schedule.Advance(First);
        Assert.True(schedule.IsDue(First.AddDays(1)));
        schedule.Advance(First.AddDays(1));

        Assert.False(schedule.IsActive);
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 1)]
    [InlineData(ScheduleFrequency.Daily, 1)]
    [InlineData(ScheduleFrequency.Weekly, 1)]
    [InlineData(ScheduleFrequency.Monthly, 1)]
    [InlineData(ScheduleFrequency.Yearly, 1)]
    [InlineData(ScheduleFrequency.Monthly, int.MaxValue)]
    public void Advance_NextRunOutOfRange_FinishesAfterLastOccurrence(ScheduleFrequency frequency, int interval)
    {
        DateTimeOffset last = new DateTimeOffset(9999, 12, 31, 23, 0, 0, TimeSpan.Zero);
        Schedule schedule = new Schedule(Guid.CreateVersion7(), frequency, last, TimeZoneInfo.Utc, interval);

        schedule.Advance(last);

        Assert.False(schedule.IsActive);
        Assert.Equal(last, schedule.NextRunAt);
        Assert.False(schedule.IsDue(DateTimeOffset.MaxValue));
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => schedule.Advance(last));
    }

    [Fact]
    public void IsDue_WorkerArrivesAfterEnd_DoesNotRunExpiredWork()
    {
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Once, First, Zone, endsAt: First);

        Assert.True(schedule.IsDue(First));
        Assert.False(schedule.IsDue(First.AddTicks(1)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => schedule.Advance(First.AddTicks(1)));
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 3, 3)]
    [InlineData(ScheduleFrequency.Weekly, 2, 336)]
    [InlineData(ScheduleFrequency.Monthly, 2, 1416)]
    [InlineData(ScheduleFrequency.Yearly, 2, 17520)]
    public void Advance_CustomInterval_UsesTheSelectedUnit(ScheduleFrequency frequency, int interval, int hours)
    {
        Schedule schedule = new Schedule(Guid.CreateVersion7(), frequency, First, Zone, interval);

        schedule.Advance(First);

        Assert.Equal(First.AddHours(hours), schedule.NextRunAt);
        Assert.True(schedule.IsActive);
    }

    [Fact]
    public void Advance_Once_RequiresActiveDueScheduleAndConsumesItOnce()
    {
        Guid assistantId = Guid.CreateVersion7();
        Schedule schedule = new Schedule(assistantId, ScheduleFrequency.Once, First, Zone);

        Assert.Equal(7, schedule.Id.Version);
        Assert.Equal(assistantId, schedule.AssistantId);
        Assert.Same(Zone, schedule.TimeZone);
        Assert.Equal(1, schedule.Interval);
        Assert.Null(schedule.EndsAt);
        Assert.Equal(First, schedule.NextRunAt);
        Assert.Equal(TimeSpan.Zero, schedule.NextRunAt.Offset);
        Assert.False(schedule.IsDue(First.AddTicks(-1)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => schedule.Advance(First.AddTicks(-1)));
        schedule.Deactivate();
        Assert.False(schedule.IsDue(First));
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => schedule.Advance(First));
        schedule.Activate();
        Assert.True(schedule.IsDue(First));
        schedule.Advance(First);

        Assert.False(schedule.IsActive);
        Assert.False(schedule.IsDue(First.AddDays(1)));
        Expect.Rule<AssistantException>(AssistantException.ScheduleFinished, schedule.Activate);
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => schedule.Advance(First));
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 1)]
    [InlineData(ScheduleFrequency.Daily, 24)]
    [InlineData(ScheduleFrequency.Weekly, 168)]
    public void Advance_LateWorker_AdvancesOneScheduledInterval(ScheduleFrequency frequency, int hours)
    {
        Schedule schedule = new Schedule(Guid.CreateVersion7(), frequency, First, Zone);

        schedule.Advance(First.AddDays(15));

        Assert.Equal(First.AddHours(hours), schedule.NextRunAt);
        Assert.True(schedule.IsActive);
        Assert.True(schedule.IsDue(First.AddDays(15)));
    }

    [Fact]
    public void Advance_Monthly_UsesLastScheduledDayAfterShortMonth()
    {
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Monthly, First.ToUniversalTime(), Zone);

        schedule.Advance(First);
        Assert.Equal(First.AddMonths(1), schedule.NextRunAt);
        schedule.Advance(schedule.NextRunAt);

        Assert.Equal(First.AddMonths(1).AddMonths(1), schedule.NextRunAt);
    }

    [Fact]
    public void Advance_Yearly_UsesLastScheduledDayAfterLeapDay()
    {
        DateTimeOffset leap = new DateTimeOffset(2024, 2, 29, 0, 15, 0, First.Offset);
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Yearly, leap, Zone);

        DateTimeOffset expected = leap;
        for (int year = 1; year <= 4; year++)
        {
            schedule.Advance(schedule.NextRunAt);
            expected = expected.AddYears(1);
            Assert.Equal(expected, schedule.NextRunAt);
        }
    }

    [Fact]
    public void Advance_DailyAcrossClockChange_KeepsLocalHour()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 3, 7, 8, 0, 0, TimeSpan.FromHours(-5));
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, morning, zone);

        schedule.Advance(morning);

        Assert.Equal(morning.AddHours(23), schedule.NextRunAt);
    }

    [Fact]
    public void Advance_NonexistentLocalTime_UsesShiftedTimeForSubsequentRuns()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 3, 7, 2, 30, 0, TimeSpan.FromHours(-5));
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, morning, zone);

        schedule.Advance(morning);
        Assert.Equal(morning.AddHours(24), schedule.NextRunAt);
        schedule.Advance(schedule.NextRunAt);

        Assert.Equal(morning.AddHours(48), schedule.NextRunAt);
    }

    [Fact]
    public void Advance_RepeatedLocalHour_UsesTheEarlierInstantOnce()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 10, 31, 1, 30, 0, TimeSpan.FromHours(-4));
        Schedule schedule = new Schedule(Guid.CreateVersion7(), ScheduleFrequency.Daily, morning, zone);

        schedule.Advance(morning);
        Assert.Equal(morning.AddHours(24), schedule.NextRunAt);
        schedule.Advance(schedule.NextRunAt);

        Assert.Equal(morning.AddHours(49), schedule.NextRunAt);
    }

    [Fact]
    public void Create_EmptyAssistantOrUnknownFrequency_RejectsSchedule()
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidSchedule,
            () => _ = new Schedule(Guid.Empty, ScheduleFrequency.Once, First, Zone));
        Expect.Rule<AssistantException>(AssistantException.InvalidSchedule,
            () => _ = new Schedule(Guid.CreateVersion7(), (ScheduleFrequency)99, First, Zone));
    }
}
