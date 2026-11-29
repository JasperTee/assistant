namespace Housing.Domain.Invoices;

/// <summary>
/// A monthly invoice for one lease of one room: a list of charge items (ADR-18). Made as a draft; issued after the owner confirms,
/// which takes its items off the room's tab; never changed after that. Payments are tracked here.
/// </summary>
public sealed class Invoice
{
    private readonly Room _room;
    private readonly int _dueDays;
    private readonly List<Payment> _payments = [];

    internal Invoice(Room room, Guid id, Guid leaseId, int year, int month, int dueDays, IReadOnlyList<ChargeItem> items)
    {
        _room = room;
        Id = id;
        LeaseId = leaseId;
        Year = year;
        Month = month;
        _dueDays = dueDays;
        Items = items;
    }

    /// <summary>The invoice's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The room it bills.</summary>
    public Guid RoomId => _room.Id;

    /// <summary>The lease it bills.</summary>
    public Guid LeaseId { get; }

    /// <summary>The year of the invoice month.</summary>
    public int Year { get; }

    /// <summary>The invoice month, 1 to 12.</summary>
    public int Month { get; }

    /// <summary>Draft, issued or voided.</summary>
    public InvoiceStatus Status { get; private set; } = InvoiceStatus.Draft;

    /// <summary>The charge items: rent and fees by month, metered fees, then the owner's items.</summary>
    public IReadOnlyList<ChargeItem> Items { get; }

    /// <summary>The sum of the items.</summary>
    public decimal TotalVnd => Items.Sum(item => item.AmountVnd);

    /// <summary>Every payment, oldest first.</summary>
    public IReadOnlyList<Payment> Payments => _payments.AsReadOnly();

    /// <summary>What has been paid.</summary>
    public decimal PaidVnd => _payments.Sum(payment => payment.AmountVnd);

    /// <summary>What is still owed.</summary>
    public decimal BalanceVnd => TotalVnd - PaidVnd;

    /// <summary>True once an issued invoice is fully paid.</summary>
    public bool IsPaid => Status == InvoiceStatus.Issued && BalanceVnd == 0;

    /// <summary>The printed number, such as "2026-11-001", set when issued.</summary>
    public string? Number { get; private set; }

    /// <summary>The day it was issued.</summary>
    public DateOnly? IssuedOn { get; private set; }

    /// <summary>The last day to pay: the issue day plus the area's due days.</summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>Why it was voided, if it was.</summary>
    public string? VoidReason { get; private set; }

    /// <summary>Issue the draft after the owner confirms it; its items leave the room's tab, and nothing on it can change after this.</summary>
    /// <param name="number">The printed number, such as "2026-11-001".</param>
    /// <param name="issuedOn">The day it is issued.</param>
    public void Issue(string number, DateOnly issuedOn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        if (Status != InvoiceStatus.Draft)
        {
            throw new InvoiceException(InvoiceException.InvoiceNotDraft);
        }

        Number = number.Trim();
        IssuedOn = issuedOn;
        DueOn = issuedOn.AddDays(_dueDays);
        Status = InvoiceStatus.Issued;
        _room.TakeOffTab(Items);
    }

    /// <summary>Void an issued invoice that was wrong and has no payments; the owner's items go back on the room's tab for the new invoice.</summary>
    /// <param name="reason">Why it is voided; required.</param>
    public void Void(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvoiceException(InvoiceException.InvoiceNotIssued);
        }

        if (_payments.Count > 0)
        {
            throw new InvoiceException(InvoiceException.InvoiceHasPayments, $"Invoice {Number} has {PaidVnd} VND paid.");
        }

        VoidReason = reason.Trim();
        Status = InvoiceStatus.Voided;
        _room.PutBackOnTab(Items.Where(item => item.FeeId is null && item.CoversMonth is null)); // the owner's items
    }

    /// <summary>
    /// Record money paid against this issued invoice. It cannot exceed the balance: choosing which invoice to pay, and what to do
    /// with an overpayment, is the app's job (ADR-18).
    /// </summary>
    /// <param name="amountVnd">The amount; more than 0 and at most the balance.</param>
    /// <param name="paidOn">The day it was paid.</param>
    /// <param name="fromDeposit">True when the deposit pays it at move-out.</param>
    /// <returns>The payment.</returns>
    public Payment Pay(decimal amountVnd, DateOnly paidOn, bool fromDeposit = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountVnd);
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvoiceException(InvoiceException.InvoiceNotIssued);
        }

        if (amountVnd > BalanceVnd)
        {
            throw new InvoiceException(InvoiceException.PaymentOverBalance, $"Invoice {Number}: {amountVnd} VND is more than the {BalanceVnd} VND still owed.");
        }

        var payment = new Payment(Guid.CreateVersion7(), amountVnd, paidOn, fromDeposit);
        _payments.Add(payment);
        return payment;
    }
}
