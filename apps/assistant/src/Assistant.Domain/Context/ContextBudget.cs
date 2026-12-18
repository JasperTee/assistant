namespace Assistant.Domain.Context;

/// <summary>Per-call limits. Reserve space for output, safety and fixed input before selecting references.</summary>
public sealed class ContextBudget
{
    public ContextBudget(int capacity, int inputLimit, int outputReserve, int safetyMargin, int fixedInput)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inputLimit);
        ArgumentOutOfRangeException.ThrowIfNegative(outputReserve);
        ArgumentOutOfRangeException.ThrowIfNegative(safetyMargin);
        ArgumentOutOfRangeException.ThrowIfNegative(fixedInput);

        long remaining = Math.Min(inputLimit, (long)capacity - outputReserve - safetyMargin) - fixedInput;
        if (remaining < 0)
        {
            throw new AssistantException(AssistantError.InsufficientBudget);
        }

        AvailableTokens = (int)remaining;
    }

    public int AvailableTokens { get; }

    /// <summary>Preserve all essentials and use the caller's priority order for remaining inputs.</summary>
    public IReadOnlyList<ContextReference> Select(ContextScope audience, DateTimeOffset now,
        IEnumerable<ContextCandidate> ranked)
    {
        ArgumentNullException.ThrowIfNull(ranked);
        if (audience is not { IsValid: true })
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        int remaining = AvailableTokens;
        List<ContextReference> selected = [];
        HashSet<Guid> sources = [];
        foreach (ContextCandidate item in ranked.OrderByDescending(candidate => candidate?.Required == true))
        {
            if (item is not { Source: not null, Revision: not null, Tokens: > 0 })
            {
                throw new AssistantException(AssistantError.InvalidContext);
            }

            ContextReference? current = item.Source.Resolve(audience, now);
            if (current is null || current != item.Revision)
            {
                if (item.Required)
                {
                    throw new AssistantException(AssistantError.ContextUnavailable);
                }

                continue;
            }

            if (!sources.Add(current.SourceId))
            {
                throw new AssistantException(AssistantError.InvalidContext);
            }

            if (item.Tokens > remaining)
            {
                if (item.Required)
                {
                    throw new AssistantException(AssistantError.InsufficientBudget);
                }

                continue;
            }

            remaining -= item.Tokens;
            selected.Add(current);
        }

        return selected.AsReadOnly();
    }
}
