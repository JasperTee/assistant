namespace Housing.Domain.Charges;

/// <summary>One fee an area charges, such as electricity, water, internet or trash (ADR-11). One unit price for the whole area.</summary>
public sealed class ChargeItem
{
    internal ChargeItem(Guid id, string name, ChargeMethod method, decimal unitPriceVnd, string? unit, bool prorateByDays)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(unitPriceVnd);
        if (method == ChargeMethod.Metered && string.IsNullOrWhiteSpace(unit))
        {
            throw new InvoiceException(InvoiceException.MeteredChargeNeedsUnit, $"{name.Trim()} is metered, so it needs a unit such as kWh or m³.");
        }

        if (method == ChargeMethod.Metered && prorateByDays)
        {
            throw new InvoiceException(InvoiceException.MeteredChargeCannotProrate, $"{name.Trim()} is metered, so it follows its readings, not the days lived.");
        }

        Id = id;
        Name = name.Trim();
        Method = method;
        UnitPriceVnd = unitPriceVnd;
        Unit = unit?.Trim();
        ProrateByDays = prorateByDays;
    }

    /// <summary>The item's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The name printed on invoices, such as "Điện".</summary>
    public string Name { get; }

    /// <summary>How the charge is worked out.</summary>
    public ChargeMethod Method { get; }

    /// <summary>The price per unit (metered), per person per month, or per room per month, in VND.</summary>
    public decimal UnitPriceVnd { get; private set; }

    /// <summary>The unit printed for a metered item, such as "kWh"; null for the others.</summary>
    public string? Unit { get; }

    /// <summary>For per-person and per-room items: charge only the days lived in a part month (true) or the whole month (false).</summary>
    public bool ProrateByDays { get; }

    /// <summary>Change the price; it applies from the next invoice, and issued invoices keep the price they used.</summary>
    /// <param name="unitPriceVnd">The new price in VND.</param>
    public void ChangePrice(decimal unitPriceVnd)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(unitPriceVnd);
        UnitPriceVnd = unitPriceVnd;
    }

    /// <summary>The exact cost of a quantity at the current price, before rounding.</summary>
    /// <param name="quantity">Units, people or rooms.</param>
    /// <returns>The cost in VND.</returns>
    public decimal Cost(decimal quantity) => quantity * UnitPriceVnd;
}
