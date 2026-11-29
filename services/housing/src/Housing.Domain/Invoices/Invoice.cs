namespace Housing.Domain.Invoices;

/// <summary>A monthly invoice for one lease of one room: rent plus bills plus extras (ADR-11). Made as a draft; issued after the owner confirms; never changed after that.</summary>
public sealed class Invoice
{
    private readonly int _dueDays;

    internal Invoice(Guid id, Guid roomId, Guid leaseId, int year, int month, int dueDays, IReadOnlyList<InvoiceLine> lines)
    {
        Id = id;
        RoomId = roomId;
        LeaseId = leaseId;
        Year = year;
        Month = month;
        _dueDays = dueDays;
        Lines = lines;
    }

    /// <summary>The invoice's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The room it bills.</summary>
    public Guid RoomId { get; }

    /// <summary>The lease it bills.</summary>
    public Guid LeaseId { get; }

    /// <summary>The year of the rent month.</summary>
    public int Year { get; }

    /// <summary>The rent month, 1 to 12.</summary>
    public int Month { get; }

    /// <summary>Draft, issued or voided.</summary>
    public InvoiceStatus Status { get; private set; } = InvoiceStatus.Draft;

    /// <summary>The lines, in order: rent and monthly charges by month, then metered charges, then extras.</summary>
    public IReadOnlyList<InvoiceLine> Lines { get; }

    /// <summary>The sum of the lines.</summary>
    public decimal TotalVnd => Lines.Sum(line => line.AmountVnd);

    /// <summary>The printed number, such as "2026-11-001", set when issued.</summary>
    public string? Number { get; private set; }

    /// <summary>The day it was issued.</summary>
    public DateOnly? IssuedOn { get; private set; }

    /// <summary>The last day to pay: the issue day plus the area's due days.</summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>Why it was voided, if it was.</summary>
    public string? VoidReason { get; private set; }

    /// <summary>Issue the draft after the owner confirms it; nothing on it can change after this.</summary>
    /// <param name="number">The printed number, such as "2026-11-001".</param>
    /// <param name="issuedOn">The day it is issued.</param>
    public void Issue(string number, DateOnly issuedOn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        if (Status != InvoiceStatus.Draft)
        {
            throw new InvoiceException(HousingErrorCode.InvoiceNotDraft, "Only a draft can be issued.");
        }

        Number = number.Trim();
        IssuedOn = issuedOn;
        DueOn = issuedOn.AddDays(_dueDays);
        Status = InvoiceStatus.Issued;
    }

    /// <summary>Void an issued invoice that was wrong; it is kept, and a new one replaces it.</summary>
    /// <param name="reason">Why it is voided; required.</param>
    public void Void(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != InvoiceStatus.Issued)
        {
            throw new InvoiceException(HousingErrorCode.InvoiceNotIssued, "Only an issued invoice can be voided.");
        }

        VoidReason = reason.Trim();
        Status = InvoiceStatus.Voided;
    }
}
