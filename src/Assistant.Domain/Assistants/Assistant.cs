using Assistant.Domain.Execution;

namespace Assistant.Domain.Assistants;

/// <summary>One assistant's instructions, permitted tools, memories, conversations and work.</summary>
public sealed class Assistant
{
    private readonly List<Conversation> _conversations = [];
    private readonly List<Schedule> _schedules = [];
    private readonly Lock _scheduleLock = new Lock();
    private readonly Lock _memoryLock = new Lock();
    private IReadOnlyList<MemoryItem> _memories = Array.Empty<MemoryItem>();

    public Assistant(string name, string instructions, IEnumerable<string> tools)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(tools);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new AssistantException(AssistantException.InvalidAssistant);
        }

        string[] names = tools.ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new AssistantException(AssistantException.InvalidTool);
        }

        Name = name;
        Instructions = instructions;
        Tools = Array.AsReadOnly(names);
        Conversations = _conversations.AsReadOnly();
        Schedules = _schedules.AsReadOnly();
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public string Name { get; }
    public string Instructions { get; }
    public IReadOnlyList<string> Tools { get; }
    public IReadOnlyList<Conversation> Conversations { get; }
    public IReadOnlyList<Schedule> Schedules { get; }
    public IReadOnlyList<MemoryItem> Memories { get { lock (_memoryLock) { return _memories; } } }

    public bool CanUse(string tool) => Tools.Contains(tool, StringComparer.Ordinal);

    /// <summary>Schedule the approved operations. For immediate work use Once with the current time.</summary>
    public Schedule AddSchedule(ExecutionTask task, ScheduleFrequency frequency, DateTimeOffset startsAt,
        TimeZoneInfo timeZone, int interval = 1, DateTimeOffset? endsAt = null)
    {
        Schedule schedule = new Schedule(task, frequency, startsAt, timeZone, interval, endsAt);
        lock (_scheduleLock)
        {
            _schedules.Add(schedule);
        }

        return schedule;
    }

    /// <summary>Return the task for one due occurrence and advance its schedule without invoking tools.</summary>
    public ExecutionTask StartScheduledTask(Schedule schedule, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        lock (_scheduleLock)
        {
            if (!_schedules.Contains(schedule))
            {
                throw new AssistantException(AssistantException.InvalidSchedule);
            }

            return schedule.Advance(now);
        }
    }

    public Conversation AddConversation()
    {
        Conversation conversation = new Conversation();
        _conversations.Add(conversation);
        return conversation;
    }

    /// <summary>Apply all changes together after the caller has reviewed the full list and resolved conflicts.</summary>
    public void ApplyMemories(IReadOnlyList<MemoryItem> reviewed, IEnumerable<MemoryItem> replacement)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        ArgumentNullException.ThrowIfNull(replacement);
        MemoryItem[] next = replacement.ToArray();
        HashSet<Guid> ids = [];
        HashSet<string> contents = new HashSet<string>(StringComparer.Ordinal);
        foreach (MemoryItem item in next)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (!ids.Add(item.Id) || !contents.Add(item.Content))
            {
                throw new AssistantException(AssistantException.DuplicateMemory);
            }
        }

        lock (_memoryLock)
        {
            if (!_memories.SequenceEqual(reviewed))
            {
                throw new AssistantException(AssistantException.MemoriesChanged);
            }

            _memories = Array.AsReadOnly(next);
        }
    }
}
