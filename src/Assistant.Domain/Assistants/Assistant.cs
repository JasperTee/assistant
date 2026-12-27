using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;

namespace Assistant.Domain.Assistants;

/// <summary>One assistant's instructions, permitted tools, memories and conversations.</summary>
public sealed class Assistant
{
    private readonly List<Conversation> _conversations = [];
    private readonly Lock _memoryLock = new Lock();
    private IReadOnlyList<MemoryItem> _memories = Array.Empty<MemoryItem>();

    public Assistant(string name, string instructions, IEnumerable<string> tools)
    {
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(tools);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new AgentException(AgentException.InvalidAssistant);
        }

        string[] names = tools.ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new AgentException(AgentException.InvalidTool);
        }

        Name = name;
        Instructions = instructions;
        Tools = Array.AsReadOnly(names);
        Conversations = _conversations.AsReadOnly();
    }

    private Assistant(Guid id, string name, string instructions, IEnumerable<string> tools)
        : this(name, instructions, tools) => Id = id;

    /// <summary>Restore a stored assistant without assigning new identities to its children.</summary>
    public static Assistant Restore(Guid id, string name, string instructions, IEnumerable<string> tools,
        IEnumerable<MemoryItem> memories, IEnumerable<Conversation> conversations)
    {
        Assistant assistant = new Assistant(id, name, instructions, tools);
        assistant.ApplyMemories([], memories);
        assistant._conversations.AddRange(conversations);
        return assistant;
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public string Name { get; }
    public string Instructions { get; }
    public IReadOnlyList<string> Tools { get; }
    public IReadOnlyList<Conversation> Conversations { get; }
    public IReadOnlyList<MemoryItem> Memories { get { lock (_memoryLock) { return _memories; } } }

    public bool CanUse(string tool) => Tools.Contains(tool, StringComparer.Ordinal);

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
                throw new AgentException(AgentException.DuplicateMemory);
            }
        }

        lock (_memoryLock)
        {
            if (!_memories.SequenceEqual(reviewed))
            {
                throw new AgentException(AgentException.MemoriesChanged);
            }

            _memories = Array.AsReadOnly(next);
        }
    }
}
