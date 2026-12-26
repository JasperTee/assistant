using Assistant.Domain.Execution;
using Assistant.Domain.Execution.Schedules;

namespace Assistant.Domain.Tests;

public class ScheduleTests
{
    private static readonly DateTimeOffset First = new DateTimeOffset(2026, 1, 31, 8, 0, 0, TimeSpan.FromHours(7));
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", First.Offset, "test", "test");

    private static ExecutionTask[] Template() => [new ExecutionTask("housing.invoice.get")];

    [Fact]
    public void Advance_OneTimeSchedule_UsesTheTaskOnTheOnceSchedule()
    {
        ExecutionTask source = new ExecutionTask("housing.invoice.get");
        Schedule schedule = new Schedule([source], ScheduleFrequency.Once, First, TimeZoneInfo.Utc);
        ExecutionTask scheduled = Assert.Single(schedule.Tasks);

        ExecutionTask task = Assert.Single(schedule.Advance(First));

        Assert.NotSame(source, scheduled);
        Assert.Same(scheduled, task);
        Assert.Empty(schedule.Tasks);
        Assert.Equal(source.Operation, task.Operation);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First));
    }

    [Fact]
    public void Advance_TwoOccurrences_CopyOnlyTheApprovedOperationsWithFreshIds()
    {
        string[] operations = ["housing.invoice.get", "housing.invoice.get", "report.send"];
        ExecutionTask[] source = operations.Select(operation => new ExecutionTask(operation)).ToArray();
        source[1] = new ExecutionTask(operations[1], System.Text.Json.JsonElement.Parse("""{"number":"A02"}"""));

        Schedule schedule = new Schedule(source, ScheduleFrequency.Daily, First, TimeZoneInfo.Utc, interval: 7);
        source[1] = new ExecutionTask("other.operation");
        IReadOnlyList<ExecutionTask> template = schedule.Tasks;
        Assert.Throws<NotSupportedException>(() => ((IList<ExecutionTask>)template).Clear());

        IReadOnlyList<ExecutionTask> first = schedule.Advance(First);
        Assert.Equal(First.AddDays(7), schedule.NextRunAt);
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First));
        IReadOnlyList<ExecutionTask> second = schedule.Advance(First.AddDays(7));

        Assert.Throws<NotSupportedException>(() => ((IList<ExecutionTask>)second).Clear());
        Assert.Equal(First.AddDays(14), schedule.NextRunAt);
        Assert.Same(template, schedule.Tasks);
        IReadOnlyList<ExecutionTask>[] batches = [template, first, second];
        Assert.Equal(9, batches.SelectMany(batch => batch).Select(task => task.Id).Distinct().Count());
        Assert.All(batches, batch =>
        {
            Assert.Equal(operations, batch.Select(task => task.Operation));
            Assert.Equal("A02", batch[1].Arguments.GetProperty("number").GetString());
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_NonPositiveInterval_RejectsSchedule(int interval)
    {
        Expect.Rule<ExecutionException>(ExecutionException.InvalidInterval,
            () => _ = new Schedule(Template(), ScheduleFrequency.Daily, First, Zone, interval));
    }

    [Fact]
    public void Create_EndBeforeStart_RejectsSchedule()
    {
        Expect.Rule<ExecutionException>(ExecutionException.InvalidScheduleRange,
            () => _ = new Schedule(Template(), ScheduleFrequency.Daily, First, Zone,
                endsAt: First.ToUniversalTime().AddTicks(-1)));
    }

    [Fact]
    public void Advance_EverySevenDays_StopsBeforeTheFirstFebruaryRun()
    {
        DateTimeOffset start = new DateTimeOffset(2027, 1, 13, 8, 0, 0, First.Offset);
        DateTimeOffset end = new DateTimeOffset(2027, 1, 31, 23, 59, 0, First.Offset);
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Daily, start, Zone, interval: 7, endsAt: end);
        IReadOnlyList<ExecutionTask> template = schedule.Tasks;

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
        Assert.Same(template, schedule.Tasks);
        IReadOnlyList<ExecutionTask> last = schedule.Advance(start.AddDays(14));

        Assert.Equal(start, schedule.StartsAt);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Empty(schedule.Tasks);
        Assert.NotSame(template, last);
        Assert.Equal("housing.invoice.get", Assert.Single(last).Operation);
        Assert.False(schedule.IsDue(start.AddDays(21)));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleFinished, schedule.Activate);
    }

    [Fact]
    public void Advance_ExactlyAtEnd_AllowsTheLastRun()
    {
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Daily, First, Zone,
            endsAt: First.AddDays(1).ToUniversalTime());

        schedule.Advance(First);
        Assert.True(schedule.IsDue(First.AddDays(1)));
        IReadOnlyList<ExecutionTask> last = schedule.Advance(First.AddDays(1));

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Empty(schedule.Tasks);
        Assert.Equal("housing.invoice.get", Assert.Single(last).Operation);
    }

    [Fact]
    public void Deactivate_FinishedSchedule_CannotMakeItResumable()
    {
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Once, First, Zone);
        schedule.Advance(First);

        schedule.Deactivate();

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleFinished, schedule.Activate);
        Assert.False(schedule.IsDue(First));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First));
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
        Schedule schedule = new Schedule(Template(), frequency, last, TimeZoneInfo.Utc, interval);

        schedule.Advance(last);

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Empty(schedule.Tasks);
        Assert.Equal(last, schedule.NextRunAt);
        Assert.False(schedule.IsDue(DateTimeOffset.MaxValue));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleFinished, schedule.Activate);
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(last));
    }

    [Theory]
    [InlineData(ScheduleFrequency.Once)]
    [InlineData(ScheduleFrequency.Daily)]
    public void IsDue_WorkerArrivesAfterEnd_ClearsExpiredTaskWithoutRunningIt(ScheduleFrequency frequency)
    {
        Schedule schedule = new Schedule(Template(), frequency, First, Zone, endsAt: First);

        Assert.True(schedule.IsDue(First));
        Assert.False(schedule.IsDue(First.AddTicks(1)));

        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.Empty(schedule.Tasks);
        Assert.False(schedule.IsDue(First));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First.AddTicks(1)));
    }

    [Fact]
    public void IsDue_PausedSchedulePastEnd_ReleasesTaskAndCannotResume()
    {
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Daily, First, Zone, endsAt: First);
        schedule.Deactivate();

        Assert.False(schedule.IsDue(First));
        Assert.NotEmpty(schedule.Tasks);
        Assert.False(schedule.IsDue(First.AddTicks(1)));

        Assert.Empty(schedule.Tasks);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleFinished, schedule.Activate);
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 3, 3)]
    [InlineData(ScheduleFrequency.Weekly, 2, 336)]
    [InlineData(ScheduleFrequency.Monthly, 2, 1416)]
    [InlineData(ScheduleFrequency.Yearly, 2, 17520)]
    public void Advance_CustomInterval_UsesTheSelectedUnit(ScheduleFrequency frequency, int interval, int hours)
    {
        Schedule schedule = new Schedule(Template(), frequency, First, Zone, interval);

        schedule.Advance(First);

        Assert.Equal(First.AddHours(hours), schedule.NextRunAt);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
    }

    [Fact]
    public void Advance_Once_RequiresActiveDueScheduleAndConsumesItOnce()
    {
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Once, First, Zone);

        Assert.Equal(7, schedule.Id.Version);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        IReadOnlyList<ExecutionTask> scheduled = schedule.Tasks;
        Assert.Equal("housing.invoice.get", Assert.Single(scheduled).Operation);
        Assert.Same(Zone, schedule.TimeZone);
        Assert.Equal(1, schedule.Interval);
        Assert.Null(schedule.EndsAt);
        Assert.Equal(First, schedule.NextRunAt);
        Assert.Equal(TimeSpan.Zero, schedule.NextRunAt.Offset);
        Assert.False(schedule.IsDue(First.AddTicks(-1)));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First.AddTicks(-1)));
        schedule.Deactivate();
        Assert.Equal(ScheduleStatus.Paused, schedule.Status);
        Assert.False(schedule.IsDue(First));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First));
        Assert.Equal(First, schedule.NextRunAt);
        Assert.Same(scheduled, schedule.Tasks);
        schedule.Activate();
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.True(schedule.IsDue(First));
        IReadOnlyList<ExecutionTask> started = schedule.Advance(First);

        Assert.Same(scheduled, started);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Assert.False(schedule.IsDue(First.AddDays(1)));
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleFinished, schedule.Activate);
        Expect.Rule<ExecutionException>(ExecutionException.ScheduleNotDue, () => schedule.Advance(First));
        Assert.Empty(schedule.Tasks);
    }

    [Theory]
    [InlineData(ScheduleFrequency.Hourly, 1)]
    [InlineData(ScheduleFrequency.Daily, 24)]
    [InlineData(ScheduleFrequency.Weekly, 168)]
    public void Advance_LateWorker_AdvancesOneScheduledInterval(ScheduleFrequency frequency, int hours)
    {
        Schedule schedule = new Schedule(Template(), frequency, First, Zone);

        schedule.Advance(First.AddDays(15));

        Assert.Equal(First.AddHours(hours), schedule.NextRunAt);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.True(schedule.IsDue(First.AddDays(15)));
    }

    [Fact]
    public void Advance_Monthly_UsesLastScheduledDayAfterShortMonth()
    {
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Monthly, First.ToUniversalTime(), Zone);

        schedule.Advance(First);
        Assert.Equal(First.AddMonths(1), schedule.NextRunAt);
        schedule.Advance(schedule.NextRunAt);

        Assert.Equal(First.AddMonths(1).AddMonths(1), schedule.NextRunAt);
    }

    [Fact]
    public void Advance_Yearly_UsesLastScheduledDayAfterLeapDay()
    {
        DateTimeOffset leap = new DateTimeOffset(2024, 2, 29, 0, 15, 0, First.Offset);
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Yearly, leap, Zone);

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
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Daily, morning, zone);

        schedule.Advance(morning);

        Assert.Equal(morning.AddHours(23), schedule.NextRunAt);
    }

    [Fact]
    public void Advance_NonexistentLocalTime_UsesShiftedTimeForSubsequentRuns()
    {
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        DateTimeOffset morning = new DateTimeOffset(2026, 3, 7, 2, 30, 0, TimeSpan.FromHours(-5));
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Daily, morning, zone);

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
        Schedule schedule = new Schedule(Template(), ScheduleFrequency.Daily, morning, zone);

        schedule.Advance(morning);
        Assert.Equal(morning.AddHours(24), schedule.NextRunAt);
        schedule.Advance(schedule.NextRunAt);

        Assert.Equal(morning.AddHours(49), schedule.NextRunAt);
    }

    [Fact]
    public void Create_EmptyTasksOrUnknownFrequency_RejectsSchedule()
    {
        Expect.Rule<ExecutionException>(ExecutionException.InvalidSchedule,
            () => _ = new Schedule([], ScheduleFrequency.Once, First, Zone));
        Expect.Rule<ExecutionException>(ExecutionException.InvalidSchedule,
            () => _ = new Schedule(Template(), (ScheduleFrequency)99, First, Zone));
        Assert.Throws<ArgumentNullException>(() => new Schedule(null!, ScheduleFrequency.Once, First, Zone));
    }
}
