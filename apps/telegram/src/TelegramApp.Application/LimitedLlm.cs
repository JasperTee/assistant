namespace TelegramApp.Application;

/// <summary>The LLM with a limit on what it may cost in a month (ADR-58). Every call of the app goes through here.</summary>
/// <param name="provider">The LLM.</param>
/// <param name="spending">What it has cost.</param>
/// <param name="limit">The most it may cost in a month, in the provider's currency.</param>
/// <param name="time">The clock; months are those of the server's time zone.</param>
public sealed class LimitedLlm(ILlmProvider provider, ILlmSpending spending, decimal limit, TimeProvider time)
{
    private const decimal NearLimit = 0.8m;

    private bool _warningDue;

    /// <summary>The most it may cost in a month.</summary>
    public decimal Limit => limit;

    /// <summary>What it has cost this month.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The cost so far.</returns>
    public Task<decimal> SpentAsync(CancellationToken cancellationToken) => spending.GetAsync(ThisMonth(), cancellationToken);

    /// <summary>Ask the LLM, unless the month's limit is reached. The last call before the limit may go a little past it.</summary>
    /// <param name="request">What to ask.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>What it answered, or null when the limit is reached.</returns>
    public async Task<LlmReply?> AskAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        DateOnly month = ThisMonth();
        if (await spending.GetAsync(month, cancellationToken) >= limit)
        {
            return null;
        }

        LlmReply reply = await provider.AskAsync(request, cancellationToken);
        // already paid for: written down even when the app is stopping
        decimal spent = await spending.AddAsync(month, reply.Cost, CancellationToken.None);
        _warningDue |= spent >= limit * NearLimit && spent - reply.Cost < limit * NearLimit;
        return reply;
    }

    /// <summary>Ask whether the owner must be told that the limit is near; true once a month.</summary>
    /// <returns>True the first time after the cost has passed 80% of the limit.</returns>
    public bool TakeWarning()
    {
        bool due = _warningDue;
        _warningDue = false;
        return due;
    }

    private DateOnly ThisMonth()
    {
        DateTimeOffset now = time.GetLocalNow();
        return new DateOnly(now.Year, now.Month, 1);
    }
}
