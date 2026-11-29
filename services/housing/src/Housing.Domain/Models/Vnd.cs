namespace Housing.Domain.Models;

/// <summary>Money rules for VND (ADR-09).</summary>
public static class Vnd
{
    private const decimal Step = 1_000m;

    /// <summary>Round to the nearest 1,000 VND; an amount exactly halfway goes to the even thousand.</summary>
    /// <param name="amount">The exact amount.</param>
    /// <returns>The rounded amount.</returns>
    public static decimal Round(decimal amount) => Math.Round(amount / Step, MidpointRounding.ToEven) * Step;
}
