namespace Assistant.Domain.Assistants;

/// <summary>Assistant configuration, conversation and memory rules.</summary>
public sealed class AgentException(AssistantError error, string? message = null)
    : AssistantException(error, message, 100)
{
    public static readonly AssistantError InvalidAssistant = new AssistantError(101, "An assistant needs a name.");
    public static readonly AssistantError InvalidTool = new AssistantError(102, "Tool names must be nonblank and unique within the assistant.");

    public static readonly AssistantError InvalidMessage = new AssistantError(111, "A message needs a valid actor and content and cannot precede the last message.");

    public static readonly AssistantError InvalidMemory = new AssistantError(121, "A memory needs content.");
    public static readonly AssistantError DuplicateMemory = new AssistantError(122, "A memory list cannot repeat an item or its content.");
    public static readonly AssistantError MemoriesChanged = new AssistantError(123, "Review all current memories before applying changes.");
}
