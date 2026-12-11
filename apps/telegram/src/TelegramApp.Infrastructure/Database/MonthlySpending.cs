namespace TelegramApp.Infrastructure.Database;

/// <summary>What the LLM has cost in a month.</summary>
/// <param name="Month">The first day of the month.</param>
/// <param name="Cost">The cost so far, in the provider's currency.</param>
public sealed record MonthlySpending(DateOnly Month, decimal Cost);
