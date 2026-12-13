namespace Housing.Domain.Billing.Entities;

/// <summary>
/// An invoice for one billing period of one room, from the area's collection day to the day before the next one: a list of charge
/// items (ADR-18, ADR-21, ADR-26). Made as a draft; issued after the owner confirms, which takes its items off the room's tab; never
/// changed after that. Payments are tracked here.
/// </summary>
public sealed class Invoice
{
    private readonly List<Payment> _payments = [];
    private readonly List<Charge> _items = [];
    private readonly int _dueDays;

    internal Invoice(Room room, Guid id, int year, int month, DateOnly? movedInOn, int dueDays, List<Charge> items)
        : this(id, room.Id, year, month, movedInOn, dueDays)
    {
        _items = items;
        foreach (Charge item in items)
        {
            item.PutOn(id);
        }
    }

    // for EF Core, which loads the items and the payments
    private Invoice(Guid id, Guid roomId, int year, int month, DateOnly? movedInOn, int dueDays)
    {
        Id = id;
        RoomId = roomId;
        Year = year;
        Month = month;
        MovedInOn = movedInOn;
        _dueDays = dueDays;
    }

    /// <summary>The invoice's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The room it bills.</summary>
    public Guid RoomId { get; }

    /// <summary>The year the period starts in.</summary>
    public int Year { get; }

    /// <summary>The month the period starts in, 1 to 12.</summary>
    public int Month { get; }

    /// <summary>On a move-in invoice, the day the tenant moved in: what the room was billed before it was another tenant's (ADR-54). Null on the others.</summary>
    public DateOnly? MovedInOn { get; }

    /// <summary>Draft, issued or voided.</summary>
    public InvoiceStatus Status { get; private set; } = InvoiceStatus.Draft;

    /// <summary>The charges: per-room and per-person charges, metered usage, then the owner's charges from the tab.</summary>
    public IReadOnlyList<Charge> Items => _items.AsReadOnly();

    /// <summary>The sum of the items.</summary>
    public decimal Total => _items.Sum(item => item.Amount);

    /// <summary>Every payment, oldest first.</summary>
    public IReadOnlyList<Payment> Payments => _payments.AsReadOnly();

    /// <summary>What has been paid.</summary>
    public decimal Paid => _payments.Sum(payment => payment.Amount);

    /// <summary>What is still owed.</summary>
    public decimal Balance => Total - Paid;

    /// <summary>True once an issued invoice is fully paid.</summary>
    public bool IsPaid => Status == InvoiceStatus.Issued && Balance == 0;

    /// <summary>The printed number, such as "2026-11-001", set when issued.</summary>
    public string? Number { get; private set; }

    /// <summary>The day it was issued.</summary>
    public DateOnly? IssuedOn { get; private set; }

    /// <summary>The last day to pay: the issue day plus the area's due days.</summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>Why it was voided, if it was.</summary>
    public string? VoidReason { get; private set; }

    /// <summary>The owner's note on the invoice, or null.</summary>
    public string? Note { get; private set; }

    /// <summary>The name of the app's image of the issued invoice, such as "2026-12-001.png", or null (ADR-52).</summary>
    public string? ImageFileName { get; private set; }

    /// <summary>The folder of that image inside the app's folder of invoice images, such as "2026-12", or null.</summary>
    public string? ImagePath { get; private set; }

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
        foreach (Charge item in _items)
        {
            item.MarkIssued();
        }
    }

    /// <summary>
    /// Void an issued invoice that was wrong and has no payments; every item on it is cancelled. Nothing goes back on the tab by itself:
    /// the app asks the owner and adds again what is still owed (ADR-21).
    /// </summary>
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
            throw new InvoiceException(InvoiceException.InvoiceHasPayments, $"Invoice {Number} has {Paid} paid.");
        }

        VoidReason = reason.Trim();
        Status = InvoiceStatus.Voided;
        foreach (Charge item in _items)
        {
            item.Cancel(VoidReason);
        }
    }

    /// <summary>
    /// Record money paid on this issued invoice, either way (ADR-30): the tenant pays what the invoice still owes (a positive amount),
    /// or, when the invoice is negative (a deposit given back on the final invoice), the owner pays the tenant back (a negative
    /// amount). A payment goes the way the balance does and never past it: choosing which invoice to pay, and what to do with an
    /// overpayment, is the app's job (ADR-18).
    /// </summary>
    /// <param name="amount">The amount, not 0: positive from the tenant, negative back to the tenant.</param>
    /// <param name="paidOn">The day it was paid.</param>
    /// <returns>The payment.</returns>
    public Payment Pay(decimal amount, DateOnly paidOn)
    {
        if (amount == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "A payment of 0 pays nothing.");
        }

        if (Status != InvoiceStatus.Issued)
        {
            throw new InvoiceException(InvoiceException.InvoiceNotIssued);
        }

        bool sameWay = Math.Sign(amount) == Math.Sign(Balance);
        if (!sameWay || Math.Abs(amount) > Math.Abs(Balance))
        {
            throw new InvoiceException(InvoiceException.PaymentOverBalance, $"Invoice {Number}: {amount} does not fit the balance of {Balance}.");
        }

        Payment payment = new Payment(Guid.CreateVersion7(), amount, paidOn);
        _payments.Add(payment);
        return payment;
    }

    /// <summary>Remove a payment recorded by mistake; the balance goes back up by its amount (ADR-39).</summary>
    /// <param name="paymentId">The payment.</param>
    public void RemovePayment(Guid paymentId)
    {
        Payment payment = _payments.Find(payment => payment.Id == paymentId) ?? throw new InvoiceException(InvoiceException.PaymentNotFound);
        _payments.Remove(payment);
    }

    /// <summary>
    /// Write a note on the invoice, such as "deposit sent back by bank transfer on 5/1"; it replaces the earlier note. A note never
    /// changes an amount, so it can be written at any time, even after the invoice is issued or voided (ADR-30).
    /// </summary>
    /// <param name="note">The note, or null or blank to remove it.</param>
    public void WriteNote(string? note) => Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    /// <summary>
    /// Keep where the app saved its image of the invoice (ADR-52); the service never reads the file. Kept again, it replaces the one kept,
    /// so the app can send it again after a failure.
    /// </summary>
    /// <param name="fileName">The file's name, such as "2026-12-001.png".</param>
    /// <param name="path">Its folder inside the app's folder of invoice images, such as "2026-12".</param>
    /// <exception cref="InvoiceException">The invoice is a draft or voided (<see cref="InvoiceException.InvoiceNotIssued"/>).</exception>
    public void RecordImage(string fileName, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvoiceException(InvoiceException.InvoiceNotIssued);
        }

        ImageFileName = fileName.Trim();
        ImagePath = path.Trim();
    }

    internal void RemoveItem(Charge item)
    {
        _items.Remove(item);
        item.TakeOffDraft();
    }

    // a replaced draft gives the owner's charges back to the tab; the charges it worked out are dropped with it
    internal void Discard()
    {
        foreach (Charge item in _items.Where(item => item.AddedOn is not null).ToList())
        {
            item.TakeOffDraft();
            _items.Remove(item);
        }
    }
}
