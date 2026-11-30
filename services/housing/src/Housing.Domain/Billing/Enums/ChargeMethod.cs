namespace Housing.Domain.Billing.Enums;

/// <summary>How a charge type is worked out (ADR-27).</summary>
public enum ChargeMethod
{
    /// <summary>Read from a meter: usage × unit price, such as electricity.</summary>
    Metered,

    /// <summary>Residents × price per person for each period, such as water by head or trash.</summary>
    PerPerson,

    /// <summary>One price per room for each period, such as rent or internet; a room can have its own price.</summary>
    PerRoom,

    /// <summary>Only when the owner adds it to a room's tab, such as a deposit, the papers or a penalty; the price is a default.</summary>
    Manual,
}
