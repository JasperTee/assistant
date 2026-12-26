using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Replies;

namespace Assistant.Application.Ports;

public interface ILlmProvider
{
    /// <summary>
    /// Generate ordered blocks with a shared fresh local reply ID and one new task per call.
    /// Map provider identifiers and replay state privately in the adapter for this turn.
    /// Transmit only approved content. The supplied history ends with the last tool exchange.
    /// </summary>
    Task<IReadOnlyList<AgentReply>> GenerateAsync(AgentContext context, IReadOnlyList<AgentReply> replies,
        CancellationToken cancellationToken);
}
