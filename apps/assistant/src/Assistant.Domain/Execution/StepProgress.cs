namespace Assistant.Domain.Execution;

internal sealed class StepProgress(ExecutionStep step, int depth)
{
    public ExecutionStep Step { get; } = step;
    public int Depth { get; } = depth;
    public StepStatus Status { get; set; }
    public Approval? Approval { get; set; }
    public Attempt? Latest { get; set; }
    public DateTimeOffset? RetryAt { get; set; }
    public ActionBinding? Dispatched { get; set; }
}
