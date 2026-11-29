namespace Housing.Domain.Models;

/// <summary>Every electricity charge of a house whose end reading falls in one month.</summary>
/// <param name="Year">The year of the month.</param>
/// <param name="Month">The month, 1 to 12.</param>
/// <param name="PricePerKwhVnd">The price used, in VND per kWh.</param>
/// <param name="Charges">One line per room and reading pair, in room order.</param>
public sealed record ElectricityBill(int Year, int Month, decimal PricePerKwhVnd, IReadOnlyList<ElectricityCharge> Charges)
{
    /// <summary>What the tenants pay in total; empty-room usage paid by the owner is left out.</summary>
    public decimal TenantsTotalVnd => Charges.Where(charge => charge.Tenant is not null).Sum(charge => charge.AmountVnd);
}
