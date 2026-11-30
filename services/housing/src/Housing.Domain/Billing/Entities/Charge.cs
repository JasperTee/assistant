namespace Housing.Domain.Billing.Entities;

/// <summary>
/// One amount on a room's tab or on an invoice (ADR-18, ADR-21, ADR-27). Every charge belongs to a <see cref="ChargeType"/>.
/// Charges the invoice works out (rent, per-person and per-room charges, metered usage) cover a range of days
/// (<see cref="StartOn"/> to <see cref="EndOn"/>) and keep how they were worked out, so the invoice can print it and later invoices can
/// continue from it. Charges the owner adds to the tab (a deposit, the papers, a penalty, a credit) have the day they were added instead.
/// </summary>
public sealed class Charge
{
    internal Charge(
        Guid id,
        Guid chargeTypeId,
        string name,
        decimal amount,
        string? note = null,
        DateOnly? startOn = null,
        DateOnly? endOn = null,
        DateOnly? addedOn = null,
        decimal? quantity = null,
        string? unit = null,
        decimal? unitPrice = null,
        IReadOnlyList<MeterSegment>? meterSegments = null)
    {
        Id = id;
        ChargeTypeId = chargeTypeId;
        Name = name;
        Amount = amount;
        Note = note;
        StartOn = startOn;
        EndOn = endOn;
        AddedOn = addedOn;
        Quantity = quantity;
        Unit = unit;
        UnitPrice = unitPrice;
        MeterSegments = meterSegments;
    }

    /// <summary>The charge's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The kind of money it is.</summary>
    public Guid ChargeTypeId { get; }

    /// <summary>The type's name when the charge was made, printed on the invoice.</summary>
    public string Name { get; }

    /// <summary>The amount; negative for a credit.</summary>
    public decimal Amount { get; }

    /// <summary>A note printed on the invoice, such as "3 days late".</summary>
    public string? Note { get; }

    /// <summary>The first day a worked-out charge covers; for a metered charge, the day of its first reading.</summary>
    public DateOnly? StartOn { get; }

    /// <summary>The last day a worked-out charge covers; for a metered charge, the day of its last reading.</summary>
    public DateOnly? EndOn { get; }

    /// <summary>The day the owner added it to the tab; null for charges the invoice works out.</summary>
    public DateOnly? AddedOn { get; }

    /// <summary>Units, people or rooms, for worked-out charges.</summary>
    public decimal? Quantity { get; }

    /// <summary>The unit of a metered charge, such as "kWh".</summary>
    public string? Unit { get; }

    /// <summary>The price used, kept even if the price changes later.</summary>
    public decimal? UnitPrice { get; }

    /// <summary>The readings behind a metered charge.</summary>
    public IReadOnlyList<MeterSegment>? MeterSegments { get; }

    /// <summary>On the tab, on a draft, issued or cancelled.</summary>
    public ChargeStatus Status { get; private set; } = ChargeStatus.OnTab;

    /// <summary>The invoice it is on, or null while it waits on the tab.</summary>
    public Guid? InvoiceId { get; private set; }

    /// <summary>Why it was cancelled, if it was.</summary>
    public string? CancelReason { get; private set; }

    internal void PutOn(Guid invoiceId)
    {
        InvoiceId = invoiceId;
        Status = ChargeStatus.Draft;
    }

    internal void TakeOffDraft()
    {
        InvoiceId = null;
        Status = ChargeStatus.OnTab;
    }

    internal void MarkIssued() => Status = ChargeStatus.Issued;

    internal void Cancel(string reason)
    {
        Status = ChargeStatus.Cancelled;
        CancelReason = reason;
    }
}
