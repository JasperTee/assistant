namespace Assistant.Application.Intelligence;

/// <summary>Tokens include cached input. Missing usage leaves the entire reservation outstanding.</summary>
public sealed record ModelResult(AgentReply? Reply, ModelResult.Usage? Charge, ModelResult.Failure? Error = null)
{
    public enum Failure
    {
        Unavailable,
        InvalidResponse,
    }

    public sealed record Usage(int InputTokens, int CachedTokens, int OutputTokens, long CostUnits)
    {
        internal ResourceUsage? Measured(ResourceUsage limit)
        {
            long tokens = (long)InputTokens + OutputTokens;
            if (InputTokens < 0 || CachedTokens < 0 || CachedTokens > InputTokens || OutputTokens < 0
                || CostUnits < 0 || tokens > limit.Tokens || CostUnits > limit.CostUnits)
            {
                return null;
            }

            return new ResourceUsage(tokens, 1, CostUnits);
        }
    }
}
