using System.Text.Json;

namespace TelegramApp.Application.Ports;

/// <summary>What the LLM answered.</summary>
/// <param name="Text">Its words, or null when it has none.</param>
/// <param name="Command">The name of the command it asks for, or null.</param>
/// <param name="Language">The language of the message it answered, as a tag such as "fr", or null when it gave no answer.</param>
/// <param name="Cost">What the call cost, in the provider's currency.</param>
/// <param name="Input">What it filled in for the command, a JSON object; null without a command.</param>
public sealed record LlmReply(string? Text, string? Command, string? Language, decimal Cost, JsonElement? Input = null);
