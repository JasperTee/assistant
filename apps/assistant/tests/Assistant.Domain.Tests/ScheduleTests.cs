using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ScheduleTests
{
    [Fact]
    public void Due_SameInstantAcrossOffsets_ProducesOneLogicalKey()
    {
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(5), "test", "test");
        Schedule schedule = new Schedule(Guid.CreateVersion7(), Guid.CreateVersion7(), zone);
        Schedule restored = new Schedule(schedule.Id, schedule.OwnerId, zone);

        Occurrence first = schedule.Due(Now, Now);
        Occurrence repeated = restored.Due(Now.ToOffset(zone.BaseUtcOffset), Now.AddMinutes(2));

        Assert.Equal(first, repeated);
        Assert.Equal(zone, schedule.TimeZone);
        Assert.NotEqual(first, schedule.Due(Now.AddHours(1), Now.AddHours(1)));
        Assert.NotEqual(first, new Schedule(Guid.CreateVersion7(), schedule.OwnerId, zone).Due(Now, Now));
    }

    [Fact]
    public void Due_EarlyOrCancelled_NoOccurrence()
    {
        Schedule schedule = new Schedule(Guid.CreateVersion7(), Guid.CreateVersion7(), TimeZoneInfo.Utc);

        Expect(AssistantError.InvalidTransition, () => schedule.Due(Now, Now.AddTicks(-1)));
        schedule.Cancel();

        Expect(AssistantError.InvalidTransition, () => schedule.Due(Now, Now));
    }
}
