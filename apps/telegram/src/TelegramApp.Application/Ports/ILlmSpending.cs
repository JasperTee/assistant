namespace TelegramApp.Application.Ports;

/// <summary>What the LLM has cost, month by month.</summary>
public interface ILlmSpending
{
    /// <summary>What a month has cost so far.</summary>
    /// <param name="month">The first day of the month.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The cost, 0 when nothing was asked.</returns>
    Task<decimal> GetAsync(DateOnly month, CancellationToken cancellationToken);

    /// <summary>Add the cost of one call.</summary>
    /// <param name="month">The first day of the month.</param>
    /// <param name="cost">What the call cost.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>What the month has cost with it.</returns>
    Task<decimal> AddAsync(DateOnly month, decimal cost, CancellationToken cancellationToken);
}
