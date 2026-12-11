namespace TelegramApp.Application.Ports;

/// <summary>Something the LLM may ask the app to do; code runs it (ADR-56).</summary>
/// <param name="Name">Its name, such as "show_status".</param>
/// <param name="Description">When to ask for it, for the LLM to read.</param>
public sealed record LlmCommand(string Name, string Description);
