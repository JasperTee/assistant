namespace Assistant.Domain.Assistants.Replies;

/// <summary>One block of a model reply. All blocks in that reply share one local ID.</summary>
public abstract class AgentReply
{
    private protected AgentReply(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public sealed override string ToString() => nameof(AgentReply);
}
