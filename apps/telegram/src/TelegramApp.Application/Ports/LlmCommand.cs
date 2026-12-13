namespace TelegramApp.Application.Ports;

/// <summary>Something the LLM may ask the app to do; code runs it (ADR-56).</summary>
/// <param name="Name">Its name, such as "show_status".</param>
/// <param name="Description">When to ask for it, for the LLM to read.</param>
/// <param name="Input">
/// What the LLM fills in for it, as the "properties" and "required" of a JSON schema object, such as
/// <c>{"properties":{"room":{"type":"string"}},"required":["room"]}</c>; null when it takes nothing. Code checks every value.
/// </param>
public sealed record LlmCommand(string Name, string Description, string? Input = null);
