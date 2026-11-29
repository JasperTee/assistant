namespace Housing.Domain.Charges;

/// <summary>A one-off charge the owner adds in chat ("late 3 days, 100k a day"). It waits for the room's next invoice; code does the multiplication, never the LLM (ADR-11).</summary>
/// <param name="Id">The extra's id.</param>
/// <param name="Description">What it is for, printed on the invoice.</param>
/// <param name="Quantity">How many (days, items).</param>
/// <param name="UnitPriceVnd">The price of one, in VND.</param>
/// <param name="AddedOn">The day the owner added it.</param>
public sealed record ExtraCharge(Guid Id, string Description, decimal Quantity, decimal UnitPriceVnd, DateOnly AddedOn)
{
    /// <summary>Quantity × unit price, to the whole đồng.</summary>
    public decimal AmountVnd => Math.Round(Quantity * UnitPriceVnd, MidpointRounding.AwayFromZero);
}
