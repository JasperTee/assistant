namespace Assistant.Domain;

public enum AssistantError
{
    InvalidPlan = 101,
    InvalidTransition = 102,
    PrerequisiteMissing = 103,
    DeadlineReached = 104,
    AttemptMismatch = 105,
    AccessDenied = 201,
    InvalidApproval = 202,
    AnalysisLimit = 301,
    InsufficientBudget = 302,
    InvalidSettlement = 303,
    InvalidContext = 401,
    ContextUnavailable = 402,
    InvalidMessage = 403,
    StaleRevision = 404,
    InvalidMemory = 405,
    InvalidCapability = 406,
}
