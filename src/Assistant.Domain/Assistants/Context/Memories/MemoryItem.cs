namespace Assistant.Domain.Assistants.Context.Memories;

/// <summary>A remembered fact. Corrections keep its identity and original creation time.</summary>
public sealed record MemoryItem
{
    public MemoryItem(string content, DateTimeOffset createdAt)
        : this(Guid.CreateVersion7(), content, createdAt)
    {
    }

    private MemoryItem(Guid id, string content, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new AgentException(AgentException.InvalidMemory);
        }

        Id = id;
        Content = content.Trim();
        CreatedAt = createdAt.ToUniversalTime();
    }

    public Guid Id { get; private set; }
    public string Content { get; }
    public DateTimeOffset CreatedAt { get; }

    public MemoryItem Revise(string content) => new MemoryItem(Id, content, CreatedAt);

    public override string ToString() => nameof(MemoryItem);
}
