using System.Text.Json;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Infrastructure.Tests;

[Collection(nameof(PostgresFixture))]
public class PostgresScheduleRepositoryTests(PostgresFixture fixture)
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2027, 1, 13, 8, 0, 0, TimeSpan.FromHours(7));

    private static async Task<Guid> AddAssistantAsync(AssistantDbContext db)
    {
        PersonalAssistant assistant = new PersonalAssistant("Home", "", ["lookup"]);
        await new PostgresAssistantRepository(db).AddAsync(assistant, default);
        return assistant.Id;
    }

    [Theory]
    [InlineData(ScheduleFrequency.Once)]
    [InlineData(ScheduleFrequency.Weekly)]
    public async Task TakeDueTasksAsync_CompetingWorkers_HandsOutOneOccurrenceInOrder(ScheduleFrequency frequency)
    {
        await using AssistantDbContext db = fixture.Open();
        await using AssistantDbContext other = fixture.Open();
        Guid id = await AddAssistantAsync(db);
        PostgresScheduleRepository store = new PostgresScheduleRepository(db);
        PostgresScheduleRepository worker = new PostgresScheduleRepository(other);
        Schedule schedule = new Schedule([new ExecutionTask("lookup", JsonElement.Parse("""{"number":"A"}""")),
            new ExecutionTask("lookup")], frequency, Now, TimeZoneInfo.Utc, 2);
        await store.AddAsync(id, schedule, default);
        Assert.Empty(await store.TakeDueTasksAsync(id, schedule.Id, Now, Now.AddMinutes(-1), default));
        Assert.Equal(schedule.Id, Assert.Single(await worker.GetDueSchedulesAsync(id, Now, default)).Id);

        IReadOnlyList<ExecutionTask>[] results = await Task.WhenAll(store.TakeDueTasksAsync(id, schedule.Id, Now, Now, default),
            worker.TakeDueTasksAsync(id, schedule.Id, Now, Now, default));
        ExecutionTask[] tasks = results.SelectMany(t => t).ToArray();
        Schedule saved = await store.GetAsync(id, schedule.Id, default);

        Assert.Single(results, batch => batch.Count == 2);
        Assert.Equal("A", tasks[0].Arguments.GetProperty("number").GetString());
        Assert.Equal(frequency == ScheduleFrequency.Once, schedule.Tasks[0].Id == tasks[0].Id);
        Assert.Empty(await worker.TakeDueTasksAsync(id, schedule.Id, Now, Now.AddMonths(1), default));
        if (frequency == ScheduleFrequency.Once)
        {
            Assert.Empty(saved.Tasks);
            Assert.Equal(ScheduleStatus.Finished, saved.Status);
        }
        else
        {
            Assert.Equal(schedule.Tasks[0].Id, saved.Tasks[0].Id);
            Assert.Equal(Now.AddDays(14), saved.NextRunAt);
            Assert.Equal(TimeZoneInfo.Utc, saved.TimeZone);
        }
    }

    [Fact]
    public async Task TakeDueTasksAsync_PausedAndExpired_ChecksOwnerBeforeCleanup()
    {
        await using AssistantDbContext db = fixture.Open();
        Guid id = await AddAssistantAsync(db);
        PostgresScheduleRepository store = new PostgresScheduleRepository(db);
        Schedule schedule = new Schedule([new ExecutionTask("lookup")], ScheduleFrequency.Daily, Now, TimeZoneInfo.Utc, endsAt: Now);
        await store.AddAsync(id, schedule, default);
        schedule.Deactivate();
        await store.UpdateAsync(id, schedule, default);
        Assert.Empty(await store.TakeDueTasksAsync(id, schedule.Id, Now, Now, default));

        DateTimeOffset later = Now.AddMinutes(1);
        RunnerException error = await Assert.ThrowsAsync<RunnerException>(() =>
            store.TakeDueTasksAsync(Guid.CreateVersion7(), schedule.Id, Now, later, default));
        Assert.Same(RunnerException.ScheduleDenied, error.Error);
        Assert.Single((await store.GetAsync(id, schedule.Id, default)).Tasks);
        Assert.Single(await store.GetDueSchedulesAsync(id, later, default));
        Assert.Empty(await store.TakeDueTasksAsync(id, schedule.Id, Now, later, default));
        Assert.Empty(Assert.Single(await store.ListAsync(id, default)).Tasks);
        await store.DeleteAsync(id, schedule.Id, default);
        Assert.Empty(await store.ListAsync(id, default));
    }

    [Fact]
    public async Task TakeDueTasksAsync_ExactEndWithFractionalMicrosecond_DeliversTheFinalTask()
    {
        await using AssistantDbContext db = fixture.Open();
        Guid id = await AddAssistantAsync(db);
        PostgresScheduleRepository store = new PostgresScheduleRepository(db);
        DateTimeOffset instant = Now.AddTicks(7);
        Schedule schedule = new Schedule([new ExecutionTask("lookup")], ScheduleFrequency.Once, instant, TimeZoneInfo.Utc, endsAt: instant);
        await store.AddAsync(id, schedule, default);

        IReadOnlyList<ExecutionTask> batch = await store.TakeDueTasksAsync(id, schedule.Id, instant, instant, default);

        Assert.Equal(schedule.Tasks[0].Id, Assert.Single(batch).Id);
    }
}
