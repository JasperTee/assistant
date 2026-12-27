namespace Assistant.Infrastructure;

/// <summary>A known integration failure. Never expose provider responses or connection details.</summary>
public sealed class InfrastructureException(AssistantError error) : AssistantException(error, null, 400)
{
    public static readonly AssistantError DatabaseUnavailable = new AssistantError(401, "The database is unavailable.");
    public static readonly AssistantError McpUnavailable = new AssistantError(411, "The tool service is unavailable.");
    public static readonly AssistantError LlmUnavailable = new AssistantError(421, "The language model is unavailable.");
    public static readonly AssistantError InvalidLlmConfiguration = new AssistantError(422, "The language model configuration is invalid.");
}
