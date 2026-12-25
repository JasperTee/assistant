using Assistant.Domain.Assistants;
using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

using PersonalAssistant = Assistants.Assistant;

public class AssistantTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void StartScheduledTask_ImmediateCommand_UsesTheTaskOnTheOnceSchedule()
    {
        PersonalAssistant assistant = new PersonalAssistant("Home", "Read.", ["housing.invoice.get"]);
        ExecutionTask source = new ExecutionTask();
        source.AddStep("housing.invoice.get");
        Schedule schedule = assistant.AddSchedule(source, ScheduleFrequency.Once, Now, TimeZoneInfo.Utc);
        ExecutionTask scheduled = Assert.IsType<ExecutionTask>(schedule.Task);

        ExecutionTask task = assistant.StartScheduledTask(schedule, Now);
        Assert.Single(task.Steps).Complete();

        Assert.Same(schedule, Assert.Single(assistant.Schedules));
        Assert.Same(scheduled, task);
        Assert.Null(schedule.Task);
        Assert.True(Assert.Single(task.Steps).IsCompleted);
        Assert.Equal(ScheduleStatus.Finished, schedule.Status);
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => assistant.StartScheduledTask(schedule, Now));
        Assert.Throws<NotSupportedException>(() => ((IList<Schedule>)assistant.Schedules).Clear());
    }

    [Fact]
    public void StartScheduledTask_TwoOccurrences_CopyOnlyTheApprovedOperationsWithFreshIds()
    {
        string[] operations = ["housing.invoice.get", "housing.invoice.get", "report.send"];
        PersonalAssistant assistant = new PersonalAssistant("Home", "Send reports.", operations.Distinct());
        ExecutionTask source = new ExecutionTask();
        foreach (string operation in operations)
        {
            source.AddStep(operation);
        }

        Schedule schedule = assistant.AddSchedule(source, ScheduleFrequency.Daily, Now, TimeZoneInfo.Utc, interval: 7);
        source.Steps[0].Complete();
        source.AddStep("other.operation");
        ExecutionTask template = Assert.IsType<ExecutionTask>(schedule.Task);
        Assert.Throws<InvalidOperationException>(() => template.AddStep("other.operation"));

        ExecutionTask first = assistant.StartScheduledTask(schedule, Now);
        Assert.All(first.Steps, step => Assert.False(step.IsCompleted));
        first.Steps[0].Complete();
        Assert.Equal(Now.AddDays(7), schedule.NextRunAt);
        Expect.Rule<AssistantException>(AssistantException.ScheduleNotDue, () => assistant.StartScheduledTask(schedule, Now));
        ExecutionTask second = assistant.StartScheduledTask(schedule, Now.AddDays(7));

        Assert.Same(schedule, Assert.Single(assistant.Schedules));
        Assert.Throws<InvalidOperationException>(() => second.AddStep("other.operation"));
        Assert.Equal(Now.AddDays(14), schedule.NextRunAt);
        Assert.True(first.Steps[0].IsCompleted);
        Assert.All(second.Steps, step => Assert.False(step.IsCompleted));
        Assert.Same(template, schedule.Task);
        Assert.All(template.Steps, step => Assert.False(step.IsCompleted));
        ExecutionTask[] tasks = [template, first, second];
        Assert.Equal(3, tasks.Select(task => task.Id).Distinct().Count());
        Assert.Equal(9, tasks.SelectMany(task => task.Steps).Select(step => step.Id).Distinct().Count());
        Assert.All(tasks, task => Assert.Equal(operations, task.Steps.Select(step => step.Operation)));
    }

    [Fact]
    public void StartScheduledTask_AnotherAssistantsSchedule_LeavesBothAssistantsUnchanged()
    {
        PersonalAssistant first = new PersonalAssistant("Home", "Read.", ["housing.invoice.get"]);
        PersonalAssistant second = new PersonalAssistant("Work", "Read.", ["housing.invoice.get"]);
        ExecutionTask source = new ExecutionTask();
        source.AddStep("housing.invoice.get");
        Schedule schedule = first.AddSchedule(source, ScheduleFrequency.Once, Now, TimeZoneInfo.Utc);

        Expect.Rule<AssistantException>(AssistantException.InvalidSchedule, () => second.StartScheduledTask(schedule, Now));

        Assert.Equal(ScheduleStatus.Active, schedule.Status);
        Assert.Equal(Now, schedule.NextRunAt);
        Assert.True(schedule.IsDue(Now));
        Assert.Same(schedule, Assert.Single(first.Schedules));
        Assert.Empty(second.Schedules);
    }

    [Fact]
    public void Create_ExplicitTools_CopiesAllowedNamesAndKeepsConversationsSeparate()
    {
        string[] tools = ["housing.invoice.get"];
        PersonalAssistant assistant = new PersonalAssistant("Home", "Summarize invoices.", tools);
        tools[0] = "housing.invoice.issue";

        Conversation first = assistant.AddConversation();
        Conversation second = assistant.AddConversation();
        Message message = first.Append(MessageActor.User, "Show invoices.", Now);

        Assert.Equal(7, assistant.Id.Version);
        Assert.Equal("Home", assistant.Name);
        Assert.Equal("Summarize invoices.", assistant.Instructions);
        Assert.Equal("housing.invoice.get", Assert.Single(assistant.Tools));
        Assert.True(assistant.CanUse("housing.invoice.get"));
        Assert.False(assistant.CanUse("housing.invoice.issue"));
        Assert.False(assistant.CanUse("other.invoice.get"));
        Assert.False(assistant.CanUse("HOUSING.invoice.get"));
        Assert.Equal([first, second], assistant.Conversations);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Same(message, Assert.Single(first.Messages));
        Assert.Empty(second.Messages);
        Assert.Throws<NotSupportedException>(() => ((IList<Conversation>)assistant.Conversations).Clear());
    }

    [Fact]
    public void Create_InvalidConfiguration_RejectsBlankNameAndInvalidTools()
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidAssistant,
            () => _ = new PersonalAssistant(" ", "Read.", []));
        Expect.Rule<AssistantException>(AssistantException.InvalidTool,
            () => _ = new PersonalAssistant("Home", "Read.", [" "]));
        Expect.Rule<AssistantException>(AssistantException.InvalidTool,
            () => _ = new PersonalAssistant("Home", "Read.", ["housing.read", "housing.read"]));
    }

    [Fact]
    public void ApplyMemories_ReviewedChanges_CorrectsAndRemovesTogetherWithoutChangingOtherItems()
    {
        PersonalAssistant assistant = new PersonalAssistant("Home", "Help.", []);
        MemoryItem style = new MemoryItem("Prefer brief replies.", Now);
        MemoryItem code = new MemoryItem("Summarize code.", Now);
        MemoryItem language = new MemoryItem("Use English.", Now);
        assistant.ApplyMemories(assistant.Memories, [style, code, language]);
        IReadOnlyList<MemoryItem> reviewed = assistant.Memories;

        MemoryItem detailed = style.Revise("Prefer detailed replies.");
        MemoryItem[] replacement = [detailed, language];
        assistant.ApplyMemories(reviewed, replacement);
        replacement[0] = code;

        Assert.Equal([detailed, language], assistant.Memories);
        Assert.Equal([style, code, language], reviewed);
        Assert.Equal("Prefer brief replies.", style.Content);
        Assert.Equal("Prefer detailed replies.", assistant.Memories[0].Content);
        Assert.Equal(style.Id, detailed.Id);
        Assert.Equal(Now.ToUniversalTime(), detailed.CreatedAt);
        Assert.Equal(TimeSpan.Zero, detailed.CreatedAt.Offset);
        Assert.Same(language, assistant.Memories[1]);
        Assert.DoesNotContain(style.Content, style.ToString(), StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => ((IList<MemoryItem>)assistant.Memories).Clear());
    }

    [Fact]
    public void ApplyMemories_StaleReviewOrDuplicate_KeepsWholeCurrentList()
    {
        PersonalAssistant assistant = new PersonalAssistant("Home", "Help.", []);
        MemoryItem first = new MemoryItem("Use short answers.", Now);
        assistant.ApplyMemories(assistant.Memories, [first]);
        IReadOnlyList<MemoryItem> reviewed = assistant.Memories;
        MemoryItem next = first.Revise("Use detailed answers.");
        assistant.ApplyMemories(reviewed, [next]);

        Expect.Rule<AssistantException>(AssistantException.MemoriesChanged, () => assistant.ApplyMemories(reviewed, []));
        Expect.Rule<AssistantException>(AssistantException.DuplicateMemory,
            () => assistant.ApplyMemories(assistant.Memories, [first, next]));
        Expect.Rule<AssistantException>(AssistantException.DuplicateMemory,
            () => assistant.ApplyMemories(assistant.Memories, [next, new MemoryItem(next.Content, Now)]));

        Assert.Same(next, Assert.Single(assistant.Memories));
    }

    [Fact]
    public void Create_BlankMemory_RejectsContent()
    {
        Expect.Rule<AssistantException>(AssistantException.InvalidMemory, () => _ = new MemoryItem(" ", Now));
    }
}
