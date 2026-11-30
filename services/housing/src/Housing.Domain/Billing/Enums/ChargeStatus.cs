namespace Housing.Domain.Billing.Enums;

/// <summary>Where a charge item is (ADR-21).</summary>
public enum ChargeStatus
{
    /// <summary>Waiting on the room's tab; on no invoice yet.</summary>
    OnTab,

    /// <summary>On a draft invoice.</summary>
    Draft,

    /// <summary>On an issued invoice; never changes after this.</summary>
    Issued,

    /// <summary>Cancelled by the owner, or on an invoice that was voided.</summary>
    Cancelled,
}
