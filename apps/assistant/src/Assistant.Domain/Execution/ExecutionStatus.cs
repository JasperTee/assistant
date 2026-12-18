namespace Assistant.Domain.Execution;

public enum ExecutionStatus
{
    Pending,
    Running,
    AwaitingApproval,
    WaitingRetry,
    CancelRequested,
    NeedsReconciliation,
    Succeeded,
    Failed,
    Cancelled,
    PartiallyCompleted,
}
