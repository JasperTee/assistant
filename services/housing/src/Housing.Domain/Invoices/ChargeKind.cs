namespace Housing.Domain.Invoices;

/// <summary>Where a charge item comes from.</summary>
public enum ChargeKind
{
    /// <summary>Rent for a month or part of it, from the lease.</summary>
    Rent,

    /// <summary>One of the area's fees: metered, per person or per room.</summary>
    Fee,

    /// <summary>Added by the owner: a late penalty, a repair, damages, or a credit from an overpayment.</summary>
    Manual,
}
