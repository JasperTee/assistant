namespace Assistant.Domain;

/// <summary>A rule broken while managing an assistant or its work.</summary>
public sealed class AssistantException(AssistantError error)
    : Exception(error?.Explanation ?? throw new ArgumentNullException(nameof(error)))
{
    public static readonly AssistantError InvalidMessage = new AssistantError(403, "A message needs a valid actor and content and cannot precede the last message.");
    public static readonly AssistantError InvalidMemory = new AssistantError(405, "A memory needs content.");
    public static readonly AssistantError InvalidAssistant = new AssistantError(501, "An assistant needs a name.");
    public static readonly AssistantError InvalidTool = new AssistantError(502, "Tool names must be nonblank and unique within the assistant.");
    public static readonly AssistantError DuplicateMemory = new AssistantError(503, "A memory list cannot repeat an item or its content.");
    public static readonly AssistantError MemoriesChanged = new AssistantError(504, "Review all current memories before applying changes.");
    public static readonly AssistantError InvalidOperationName = new AssistantError(601, "A step needs an operation name.");

    public static readonly AssistantError InvalidSchedule = new AssistantError(701, "A schedule must belong to this assistant and have a valid frequency and at least one step.");
    public static readonly AssistantError ScheduleNotDue = new AssistantError(702, "Only an active schedule that is due can advance.");
    public static readonly AssistantError ScheduleFinished = new AssistantError(703, "A finished schedule cannot run again.");
    public static readonly AssistantError InvalidInterval = new AssistantError(704, "The schedule interval must be positive.");
    public static readonly AssistantError InvalidScheduleRange = new AssistantError(705, "A schedule cannot end before it starts.");

    public AssistantError Error { get; } = error;
}
