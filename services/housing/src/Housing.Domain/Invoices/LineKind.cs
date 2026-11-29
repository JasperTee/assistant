namespace Housing.Domain.Invoices;

/// <summary>What an invoice line is for.</summary>
public enum LineKind
{
    /// <summary>Rent for one month (or part of it).</summary>
    Rent,

    /// <summary>One of the area's charge items.</summary>
    Charge,

    /// <summary>A one-off extra the owner added (a late penalty, a repair).</summary>
    Extra,
}
