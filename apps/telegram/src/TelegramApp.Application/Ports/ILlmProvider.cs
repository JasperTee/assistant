namespace TelegramApp.Application.Ports;

/// <summary>An LLM, whoever makes it (ADR-06).</summary>
public interface ILlmProvider
{
    /// <summary>Ask once. Nothing is remembered between two calls.</summary>
    /// <param name="request">What to ask.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>What it answered, and what that cost.</returns>
    Task<LlmReply> AskAsync(LlmRequest request, CancellationToken cancellationToken);
}
