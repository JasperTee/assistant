namespace Housing.Domain.Charges;

/// <summary>How a charge item is worked out (ADR-11).</summary>
public enum ChargeMethod
{
    /// <summary>Read from a meter: usage × unit price.</summary>
    Metered,

    /// <summary>Residents on the invoice date × price per person per month.</summary>
    PerPerson,

    /// <summary>One price per room per month.</summary>
    PerRoom,
}
