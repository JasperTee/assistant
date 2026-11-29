namespace Housing.Domain.Invoices;

/// <summary>
/// One amount on a room's tab or on an invoice (ADR-18, ADR-21): a name, an amount, an optional note and the period it is billed in.
/// Whether it is rent, a fee or the owner's item follows from <see cref="FeeId"/> and <see cref="CoversMonth"/>.
/// Rent and fee items also keep how they were worked out, so the invoice can print it and later invoices can continue from it.
/// </summary>
public sealed class ChargeItem
{
    internal ChargeItem(
        Guid id,
        string? name,
        decimal amount,
        DateOnly period,
        string? note = null,
        Guid? feeId = null,
        DateOnly? coversMonth = null,
        int? days = null,
        decimal? quantity = null,
        string? unit = null,
        decimal? unitPrice = null,
        IReadOnlyList<MeterSegment>? meterSegments = null)
    {
        Id = id;
        Name = name;
        Amount = amount;
        Period = period;
        Note = note;
        FeeId = feeId;
        CoversMonth = coversMonth;
        Days = days;
        Quantity = quantity;
        Unit = unit;
        UnitPrice = unitPrice;
        MeterSegments = meterSegments;
    }

    /// <summary>The item's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The fee's name or the owner's label ("Late payment"); null for rent, which the presenter names.</summary>
    public string? Name { get; }

    /// <summary>The amount; negative for a refund or a credit.</summary>
    public decimal Amount { get; }

    /// <summary>The month whose invoice it goes on (first day of that month).</summary>
    public DateOnly Period { get; }

    /// <summary>A note printed on the invoice, such as "3 days late".</summary>
    public string? Note { get; }

    /// <summary>The area's fee, for fee items.</summary>
    public Guid? FeeId { get; }

    /// <summary>The month a rent or monthly fee item pays for (first day); null for metered and the owner's items.</summary>
    public DateOnly? CoversMonth { get; }

    /// <summary>Rent days charged in that month; negative for a refund after a move-out.</summary>
    public int? Days { get; }

    /// <summary>Units, people or rooms, for fee items.</summary>
    public decimal? Quantity { get; }

    /// <summary>The unit of a metered fee, such as "kWh".</summary>
    public string? Unit { get; }

    /// <summary>The price used, kept even if the fee's price changes later.</summary>
    public decimal? UnitPrice { get; }

    /// <summary>The readings behind a metered item.</summary>
    public IReadOnlyList<MeterSegment>? MeterSegments { get; }

    /// <summary>On the tab, on a draft, issued or cancelled.</summary>
    public ChargeItemStatus Status { get; private set; } = ChargeItemStatus.OnTab;

    /// <summary>The invoice it is on, or null while it waits on the tab.</summary>
    public Guid? InvoiceId { get; private set; }

    /// <summary>Why it was cancelled, if it was.</summary>
    public string? CancelReason { get; private set; }

    internal void PutOn(Guid invoiceId)
    {
        InvoiceId = invoiceId;
        Status = ChargeItemStatus.Draft;
    }

    internal void TakeOffDraft()
    {
        InvoiceId = null;
        Status = ChargeItemStatus.OnTab;
    }

    internal void MarkIssued() => Status = ChargeItemStatus.Issued;

    internal void Cancel(string reason)
    {
        Status = ChargeItemStatus.Cancelled;
        CancelReason = reason;
    }
}
