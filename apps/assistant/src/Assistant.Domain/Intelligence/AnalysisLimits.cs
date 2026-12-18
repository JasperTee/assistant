namespace Assistant.Domain.Intelligence;

/// <summary>Finite bounds supplied by the host for the entire plan, including dynamic work.</summary>
public sealed record AnalysisLimits(int MaxSteps, int MaxDepth, int MaxConcurrent, int MaxAttemptsPerStep)
{
    internal void Validate()
    {
        if (MaxSteps <= 0 || MaxDepth < 0 || MaxConcurrent <= 0 || MaxAttemptsPerStep <= 0)
        {
            throw new AssistantException(AssistantError.AnalysisLimit);
        }
    }

    internal void Check(ExecutionStrategy strategy, RiskLevel risk, int depth, int count)
    {
        if (depth > MaxDepth || count > MaxSteps)
        {
            throw new AssistantException(AssistantError.AnalysisLimit);
        }

        if (!Enum.IsDefined(strategy) || ((depth > 0 || strategy != ExecutionStrategy.Direct) && risk != RiskLevel.Read))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }
    }
}
