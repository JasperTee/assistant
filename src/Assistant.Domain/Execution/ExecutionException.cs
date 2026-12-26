namespace Assistant.Domain.Execution;

/// <summary>Task and schedule rules.</summary>
public sealed class ExecutionException(AssistantError error, string? message = null)
    : AssistantException(error, message, 200)
{
    public static readonly AssistantError InvalidOperationName = new AssistantError(201, "A task needs an operation name.");
    public static readonly AssistantError InvalidArguments = new AssistantError(202, "Task arguments must be a JSON object.");

    public static readonly AssistantError InvalidSchedule = new AssistantError(211, "A schedule must have a valid frequency and at least one task.");
    public static readonly AssistantError ScheduleNotDue = new AssistantError(212, "Only an active schedule that is due can advance.");
    public static readonly AssistantError ScheduleFinished = new AssistantError(213, "A finished schedule cannot run again.");
    public static readonly AssistantError InvalidInterval = new AssistantError(214, "The schedule interval must be positive.");
    public static readonly AssistantError InvalidScheduleRange = new AssistantError(215, "A schedule cannot end before it starts.");
}
