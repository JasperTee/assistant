namespace TelegramApp.Application.Ports;

/// <summary>One question to the LLM.</summary>
/// <param name="Instructions">Who it is and what it may do; the same on every call, so the provider can keep it ready.</param>
/// <param name="Message">What to answer.</param>
/// <param name="Commands">What it may ask the app to do instead of answering itself.</param>
public sealed record LlmRequest(string Instructions, string Message, IReadOnlyList<LlmCommand> Commands);
