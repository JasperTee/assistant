namespace Housing.Domain.Models;

/// <summary>Turns kWh into money (ADR-09).</summary>
public static class ElectricityPricing
{
    private const decimal RoundingStepVnd = 1_000m;

    /// <summary>Price the usage and round to the nearest 1,000 VND; an amount exactly halfway goes to the even thousand.</summary>
    /// <param name="usedKwh">The kWh used.</param>
    /// <param name="pricePerKwhVnd">The price in VND per kWh.</param>
    /// <returns>The amount in VND, a whole number of thousands.</returns>
    public static decimal Charge(int usedKwh, decimal pricePerKwhVnd)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(usedKwh);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pricePerKwhVnd);
        var exactVnd = usedKwh * pricePerKwhVnd;
        return Math.Round(exactVnd / RoundingStepVnd, MidpointRounding.ToEven) * RoundingStepVnd;
    }
}
