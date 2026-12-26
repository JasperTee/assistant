using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;

namespace Assistant.Domain.Assistants.Context;

/// <summary>Stable inputs for one question, including the selected conversation.</summary>
public sealed record AgentContext(
    string Instructions,
    IReadOnlyList<MemoryItem> Memories,
    IReadOnlyList<Message> Messages,
    IReadOnlyList<string> Tools)
{
    public override string ToString() => nameof(AgentContext);
}
