namespace Assistant.Domain.Reliability;

public enum AttemptOutcome
{
    Uncertain,
    Succeeded,
    Failed,
    SafeToRetry,
}
