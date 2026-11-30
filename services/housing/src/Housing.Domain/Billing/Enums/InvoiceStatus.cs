namespace Housing.Domain.Billing.Enums;

/// <summary>Where an invoice is in its life.</summary>
public enum InvoiceStatus
{
    /// <summary>Made but not sent; the owner reviews it (Excel and a list in chat) before issuing.</summary>
    Draft,

    /// <summary>Sent; never changed after this.</summary>
    Issued,

    /// <summary>Cancelled with a reason; kept, and a new invoice replaces it.</summary>
    Voided,
}
