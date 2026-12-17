namespace Assistant.Domain.Execution;

public enum StepStatus
{
    Pending,
    AwaitingApproval,
    Approved,
    Running,
    WaitingRetry,
    NeedsReconciliation,
    Succeeded,
    Failed,
    Cancelled,
}
