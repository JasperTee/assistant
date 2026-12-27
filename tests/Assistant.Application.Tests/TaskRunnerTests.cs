using System.Text.Json;
using Assistant.Application.Ports;
using Assistant.Contracts;
using Assistant.Domain;
using Assistant.Domain.Execution;
using Assistant.Domain.Execution.Schedules;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Application.Tests;

public class TaskRunnerTests
{
    internal const string Read = "housing.invoice.get";
    private static readonly DateTimeOffset Now = new DateTimeOffset(2027, 1, 13, 8, 0, 0, TimeSpan.FromHours(7));
    private readonly PersonalAssistant _assistant = new PersonalAssistant("Home", "Read.", [Read]);
    private readonly Tools _tools = new Tools();
    private readonly Store _store = new Store();

    internal static ExecutionTask Invoice(string number) =>
        new ExecutionTask(Read, JsonSerializer.SerializeToElement(new { number }));

    [Fact]
    public async Task RunAsync_CommandWithTwoLookups_ReturnsBothResultsByTaskIdWithoutAnAgent()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask first = Invoice("A01");
        ExecutionTask second = Invoice("A02");

        IReadOnlyList<ToolResult> results = await runner.RunAsync(_assistant, [first, second], CancellationToken.None);

        Assert.Equal([first.Id, second.Id], _tools.Calls);
        Assert.Equal([first.Id, second.Id], results.Select(result => result.TaskId));
        Assert.Equal(["A01", "A02"], results.Select(result => result.Content));
        Assert.DoesNotContain("A01", results[0].ToString(), StringComparison.Ordinal);
        Assert.Empty(_store.Claims);
    }

    [Fact]
    public async Task RunAsync_DuplicateTaskInBatch_RejectsBeforeDispatch()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask task = Invoice("A01");

        await Assert.ThrowsAsync<ArgumentException>(() => runner.RunAsync(_assistant, [task, task], CancellationToken.None));

        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task RunAsync_SameReadInSeparateBatches_RunsBothRequests()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask task = Invoice("A01");

        ToolResult first = Assert.Single(await runner.RunAsync(_assistant, [task], CancellationToken.None));
        ToolResult second = Assert.Single(await runner.RunAsync(_assistant, [task], CancellationToken.None));

        Assert.Equal([task.Id, task.Id], _tools.Calls);
        Assert.Equal(new ToolResult(task.Id, "A01"), first);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task RunAsync_UnlistedTool_RejectsBeforeDispatch()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask other = new ExecutionTask("other.read");

        await Expect.RuleAsync<RunnerException>(RunnerException.ToolDenied, () =>
            runner.RunAsync(_assistant, [Invoice("A01"), other], CancellationToken.None));

        Assert.Empty(_tools.Calls);
    }

    [Theory]
    [InlineData(RiskLevel.Forbidden)]
    [InlineData(RiskLevel.WriteSelf)]
    [InlineData(RiskLevel.External)]
    [InlineData((RiskLevel)99)]
    public async Task RunAsync_ForbiddenOrUnconfirmed_StopsBeforeDispatch(RiskLevel risk)
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        _tools.Risk = risk;
        ExecutionTask task = Invoice("A01");

        AssistantError rule = risk is RiskLevel.WriteSelf or RiskLevel.External
            ? RunnerException.ConfirmationRequired : RunnerException.ToolDenied;
        await Expect.RuleAsync<RunnerException>(rule, () => runner.RunAsync(_assistant, [task], CancellationToken.None));

        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task RunAsync_ConfirmedWrite_OnlyRunsTheExactConfirmedTask()
    {
        TaskRunner runner = new TaskRunner(_tools, _store, _store.TryConsumeConfirmationAsync);
        _tools.Risk = RiskLevel.WriteSelf;
        ExecutionTask task = Invoice("A01");
        _store.Confirmed = (_assistant.Id, task.Id);

        await runner.RunAsync(_assistant, [task], CancellationToken.None);
        await Expect.RuleAsync<RunnerException>(RunnerException.ConfirmationRequired, () =>
            runner.RunAsync(_assistant, [task], CancellationToken.None));
        await Expect.RuleAsync<RunnerException>(RunnerException.ConfirmationRequired, () =>
            runner.RunAsync(_assistant, [Invoice("A01")], CancellationToken.None));

        Assert.Equal(task.Id, Assert.Single(_tools.Calls));
        Assert.Null(_store.Confirmed);
    }

    [Fact]
    public async Task RunAsync_ToolRejectsCommand_PropagatesBusinessErrorAndStopsBatch()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask failed = Invoice("A01");
        _tools.Failures[failed.Id] = new ToolException("housing", 311, "Duplicate charge type.");

        ToolException error = await Assert.ThrowsAsync<ToolException>(() =>
            runner.RunAsync(_assistant, [failed, Invoice("A02")], CancellationToken.None));

        Assert.Same(_tools.Failures[failed.Id], error);
        Assert.Equal("housing", error.Service);
        Assert.Equal(311, error.Code);
        Assert.Equal(failed.Id, Assert.Single(_tools.Calls));
    }

    [Fact]
    public async Task RunAsync_WrongResultId_StopsBatch()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask mismatched = Invoice("A02");
        _tools.WrongId = true;

        await Expect.RuleAsync<RunnerException>(RunnerException.InvalidToolResult, () =>
            runner.RunAsync(_assistant, [mismatched, Invoice("A03")], CancellationToken.None));

        Assert.Equal(mismatched.Id, Assert.Single(_tools.Calls));
    }

    [Fact]
    public async Task RunAsync_Cancelled_LeavesWorkUntouched()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        ExecutionTask task = Invoice("A01");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(_assistant, [task], new CancellationToken(true)));

        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task RunDueAsync_Once_ClaimsOriginalInstantAndReturnsStoredIdsOnlyOnce()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        Schedule schedule = new Schedule([Invoice("A01"), Invoice("A02")], ScheduleFrequency.Once, Now, TimeZoneInfo.Utc);
        _store.Schedules.Add((_assistant.Id, schedule.Id), schedule);
        IReadOnlyList<ExecutionTask> tasks = schedule.Tasks;

        Assert.Empty(await runner.RunDueAsync(_assistant, schedule, Now.AddMinutes(-1), CancellationToken.None));
        IReadOnlyList<ToolResult> results = await runner.RunDueAsync(_assistant, schedule, Now.AddMinutes(1), CancellationToken.None);
        Assert.Empty(await runner.RunDueAsync(_assistant, schedule, Now.AddMinutes(2), CancellationToken.None));

        Assert.Equal((schedule.Id, Now.ToUniversalTime()), Assert.Single(_store.Claims));
        Assert.Equal(tasks.Select(task => task.Id), results.Select(result => result.TaskId));
        Assert.Equal(2, _tools.Calls.Count);
        Assert.Empty(schedule.Tasks);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
    }

    [Fact]
    public async Task RunDueAsync_ClaimedTaskFails_PropagatesErrorWithoutReplayingOccurrence()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        Schedule schedule = new Schedule([Invoice("A01")], ScheduleFrequency.Once, Now, TimeZoneInfo.Utc);
        _store.Schedules.Add((_assistant.Id, schedule.Id), schedule);
        Guid taskId = Assert.Single(schedule.Tasks).Id;
        _tools.Failures[taskId] = new ToolException("housing", 311, "Duplicate charge type.");

        ToolException error = await Assert.ThrowsAsync<ToolException>(() =>
            runner.RunDueAsync(_assistant, schedule, Now, CancellationToken.None));

        Assert.Equal("housing", error.Service);
        Assert.Equal(311, error.Code);
        Assert.Empty(await runner.RunDueAsync(_assistant, schedule, Now, CancellationToken.None));
        Assert.Single(_store.Claims);
        Assert.Equal(taskId, Assert.Single(_tools.Calls));
    }

    [Fact]
    public async Task RunDueAsync_Recurring_PreservesArgumentsAndUsesFreshTaskIds()
    {
        TaskRunner runner = new TaskRunner(_tools, _store);
        Schedule schedule = new Schedule([Invoice("A01")], ScheduleFrequency.Daily, Now, TimeZoneInfo.Utc);
        _store.Schedules.Add((_assistant.Id, schedule.Id), schedule);

        ToolResult first = Assert.Single(await runner.RunDueAsync(_assistant, schedule, Now, CancellationToken.None));
        ToolResult second = Assert.Single(await runner.RunDueAsync(_assistant, schedule, Now.AddDays(1), CancellationToken.None));

        Assert.Equal("A01", first.Content);
        Assert.Equal(first.Content, second.Content);
        Assert.NotEqual(first.TaskId, second.TaskId);
        Assert.NotEqual(second.TaskId, Assert.Single(schedule.Tasks).Id);
        Assert.Equal(Now.AddDays(2), schedule.NextRunAt);
    }

    [Fact]
    public async Task RunDueAsync_OccurrenceAlreadyClaimedElsewhere_DoesNotInvokeTools()
    {
        Schedule schedule = new Schedule([Invoice("A01")], ScheduleFrequency.Daily, Now, TimeZoneInfo.Utc);
        _store.Schedules.Add((_assistant.Id, schedule.Id), schedule);
        _store.Claims.Add((schedule.Id, Now.ToUniversalTime()));
        TaskRunner runner = new TaskRunner(_tools, _store);

        IReadOnlyList<ToolResult> results = await runner.RunDueAsync(_assistant, schedule, Now, CancellationToken.None);

        Assert.Empty(results);
        Assert.Empty(_tools.Calls);
        Assert.Equal(Now, schedule.NextRunAt);
        Assert.Single(schedule.Tasks);
    }

    [Fact]
    public async Task RunDueAsync_PausedAndExpired_ReleasesTasksWithoutDispatch()
    {
        Schedule schedule = new Schedule([Invoice("A01")], ScheduleFrequency.Daily, Now, TimeZoneInfo.Utc, endsAt: Now);
        _store.Schedules.Add((_assistant.Id, schedule.Id), schedule);
        schedule.Deactivate();
        TaskRunner runner = new TaskRunner(_tools, _store);

        IReadOnlyList<ToolResult> results = await runner.RunDueAsync(_assistant, schedule, Now.AddTicks(1), CancellationToken.None);

        Assert.Empty(results);
        Assert.Empty(_tools.Calls);
        Assert.Empty(schedule.Tasks);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
    }

    [Fact]
    public async Task RunDueAsync_ForeignSchedule_DoesNotAdvanceOrRun()
    {
        PersonalAssistant other = new PersonalAssistant("Other", "", [Read]);
        Schedule schedule = new Schedule([Invoice("A01")], ScheduleFrequency.Once, Now, TimeZoneInfo.Utc);
        _store.Schedules.Add((other.Id, schedule.Id), schedule);
        TaskRunner runner = new TaskRunner(_tools, _store);

        await Expect.RuleAsync<RunnerException>(RunnerException.ScheduleDenied, () => runner.RunDueAsync(_assistant, schedule, Now, CancellationToken.None));

        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.Equal(Now, schedule.NextRunAt);
        Assert.Single(schedule.Tasks);
        Assert.Empty(_tools.Calls);
        Assert.Empty(_store.Claims);
        Assert.True(schedule.IsDue(Now));
    }

    [Fact]
    public async Task RunDueAsync_UnknownExpiredSchedule_RejectsBeforeCheckingExpiry()
    {
        Schedule schedule = new Schedule([Invoice("A01")], ScheduleFrequency.Once, Now, TimeZoneInfo.Utc, endsAt: Now);
        TaskRunner runner = new TaskRunner(_tools, _store);

        await Expect.RuleAsync<RunnerException>(RunnerException.ScheduleDenied, () => runner.RunDueAsync(_assistant, schedule, Now.AddDays(1), CancellationToken.None));

        Assert.Single(schedule.Tasks);
        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.Empty(_store.Claims);
        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task RunAsync_AccessRevokedAtInvocation_StopsWithToolDenied()
    {
        ExecutionTask task = Invoice("A01");
        _tools.Failures[task.Id] = new UnauthorizedAccessException("Private details.");
        TaskRunner runner = new TaskRunner(_tools, _store);

        await Expect.RuleAsync<RunnerException>(RunnerException.ToolDenied, () => runner.RunAsync(_assistant, [task, Invoice("A02")], CancellationToken.None));

        Assert.Equal(task.Id, Assert.Single(_tools.Calls));
    }

    internal sealed class Tools : IToolClient
    {
        public List<Guid> Calls { get; } = [];
        public RiskLevel Risk { get; set; } = RiskLevel.Read;
        public Dictionary<Guid, Exception> Failures { get; } = [];
        public bool WrongId { get; set; }

        public Task<RiskLevel> GetAuthorizedRiskAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken) =>
            Task.FromResult(Risk);

        public Task<ToolResult> InvokeAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
        {
            Calls.Add(task.Id);
            if (Failures.TryGetValue(task.Id, out Exception? failure))
            {
                return Task.FromException<ToolResult>(failure);
            }

            return Task.FromResult(new ToolResult(WrongId ? Guid.CreateVersion7() : task.Id,
                task.Arguments.GetProperty("number").GetString()!));
        }
    }

    internal sealed class Store : IScheduleRepository
    {
        public (Guid AssistantId, Guid TaskId)? Confirmed { get; set; }
        public Dictionary<(Guid AssistantId, Guid ScheduleId), Schedule> Schedules { get; } = [];
        public HashSet<(Guid ScheduleId, DateTimeOffset DueAt)> Claims { get; } = [];

        public Task<Schedule> GetAsync(Guid assistantId, Guid scheduleId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Schedule>> ListAsync(Guid assistantId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Schedule>> GetDueSchedulesAsync(Guid assistantId, DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AddAsync(Guid assistantId, Schedule schedule, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task UpdateAsync(Guid assistantId, Schedule schedule, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(Guid assistantId, Guid scheduleId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> TryConsumeConfirmationAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
        {
            bool allowed = Confirmed == (assistantId, task.Id);
            if (allowed)
            {
                Confirmed = null;
            }

            return Task.FromResult(allowed);
        }

        public Task<IReadOnlyList<ExecutionTask>> TakeDueTasksAsync(Guid assistantId, Guid scheduleId,
            DateTimeOffset dueAt, DateTimeOffset now, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Schedules.TryGetValue((assistantId, scheduleId), out Schedule? schedule))
            {
                throw new RunnerException(RunnerException.ScheduleDenied);
            }

            IReadOnlyList<ExecutionTask> tasks = schedule.NextRunAt == dueAt && schedule.IsDue(now) && Claims.Add((schedule.Id, dueAt))
                ? schedule.Advance(now)
                : [];
            return Task.FromResult(tasks);
        }
    }
}
