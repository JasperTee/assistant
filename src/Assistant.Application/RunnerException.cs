using Assistant.Domain;

namespace Assistant.Application;

/// <summary>A known failure that stops the current application run.</summary>
public sealed class RunnerException(AssistantError error, string? message = null)
    : AssistantException(error, message, 300)
{
    public static readonly AssistantError InvalidReply = new AssistantError(301, "The model returned an invalid reply.");
    public static readonly AssistantError RoundLimit = new AssistantError(302, "The model requested more tools at the turn limit.");
    public static readonly AssistantError ConversationDenied = new AssistantError(303, "The conversation is unavailable to this assistant.");

    public static readonly AssistantError ToolDenied = new AssistantError(311, "The tool is not authorized for this request.");
    public static readonly AssistantError ConfirmationRequired = new AssistantError(312, "This action requires confirmation.");
    public static readonly AssistantError InvalidToolResult = new AssistantError(313, "The tool did not return a valid result for this task.");
    public static readonly AssistantError ScheduleDenied = new AssistantError(314, "The schedule is unavailable to this assistant.");
}
