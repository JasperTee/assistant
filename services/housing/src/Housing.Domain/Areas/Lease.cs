namespace Housing.Domain.Areas;

/// <summary>
/// A rental contract: the electronic copy of the paper, kept by the owner and by every tenant on it (ADR-20), plus what happened
/// after signing (the real move-in and move-out days, the deposit given back). Invoices read the rent and the dates from it.
/// A renewal, also at a new price, is a new lease.
/// </summary>
public sealed class Lease : Document
{
    /// <summary>Copy a contract from the paper; <see cref="Owner.SignLease"/> then attaches it to its room and its people.</summary>
    /// <param name="id">The lease's id.</param>
    /// <param name="number">The contract number, such as "HĐ-2026-012".</param>
    /// <param name="signedOn">The day it was signed.</param>
    /// <param name="landlord">The landlord as written (bên A).</param>
    /// <param name="renter">The renter as written (bên B).</param>
    /// <param name="premises">The room and address as written, such as "P2, 12 An Tây".</param>
    /// <param name="startOn">The first day written in the contract.</param>
    /// <param name="contractEndOn">The last day written in the contract; after the first day.</param>
    /// <param name="monthlyRent">The monthly rent.</param>
    /// <param name="deposit">The deposit.</param>
    /// <param name="paymentDay">The day of the month rent is paid, if written.</param>
    /// <param name="maxOccupants">The most people allowed to live there, if written.</param>
    /// <param name="terms">Any other terms, as free text.</param>
    /// <param name="movedInOn">The day the tenant actually moves in, if not the first day; rent is billed from this day.</param>
    /// <param name="firstInvoice">Overrides the area's first-invoice setting for this lease, if given.</param>
    public Lease(
        Guid id,
        string number,
        DateOnly signedOn,
        LeaseParty landlord,
        LeaseParty renter,
        string premises,
        DateOnly startOn,
        DateOnly contractEndOn,
        decimal monthlyRent,
        decimal deposit,
        int? paymentDay = null,
        int? maxOccupants = null,
        string? terms = null,
        DateOnly? movedInOn = null,
        FirstInvoice? firstInvoice = null)
        : base(id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentNullException.ThrowIfNull(landlord);
        ArgumentNullException.ThrowIfNull(renter);
        if (contractEndOn <= startOn)
        {
            throw new RoomException(RoomException.LeaseEndsBeforeStart);
        }

        ArgumentOutOfRangeException.ThrowIfNegative(monthlyRent);
        ArgumentOutOfRangeException.ThrowIfNegative(deposit);
        Number = number.Trim();
        SignedOn = signedOn;
        Landlord = landlord;
        Renter = renter;
        Premises = premises?.Trim() ?? string.Empty;
        StartOn = startOn;
        ContractEndOn = contractEndOn;
        MonthlyRent = monthlyRent;
        Deposit = deposit;
        PaymentDay = paymentDay;
        MaxOccupants = maxOccupants;
        Terms = string.IsNullOrWhiteSpace(terms) ? null : terms.Trim();
        MovedInOn = movedInOn ?? startOn;
        FirstInvoice = firstInvoice;
    }

    // for EF Core, which sets every property, the two parties included
    private Lease(Guid id)
        : base(id)
    {
        Number = null!;
        Landlord = null!;
        Renter = null!;
        Premises = null!;
    }

    /// <summary>The contract number.</summary>
    public string Number { get; }

    /// <summary>The day it was signed.</summary>
    public DateOnly SignedOn { get; }

    /// <summary>The landlord as written (bên A).</summary>
    public LeaseParty Landlord { get; }

    /// <summary>The renter as written (bên B).</summary>
    public LeaseParty Renter { get; }

    /// <summary>The room and address as written.</summary>
    public string Premises { get; }

    /// <summary>The first day written in the contract.</summary>
    public DateOnly StartOn { get; }

    /// <summary>The last day written in the contract.</summary>
    public DateOnly ContractEndOn { get; }

    /// <summary>The monthly rent.</summary>
    public decimal MonthlyRent { get; }

    /// <summary>The deposit.</summary>
    public decimal Deposit { get; }

    /// <summary>The day of the month rent is paid, if written.</summary>
    public int? PaymentDay { get; }

    /// <summary>The most people allowed to live there, if written.</summary>
    public int? MaxOccupants { get; }

    /// <summary>Any other terms, as free text.</summary>
    public string? Terms { get; }

    /// <summary>The room it lets, once signed.</summary>
    public Guid? RoomId { get; private set; }

    /// <summary>The day the tenant actually moved in; rent is billed from this day.</summary>
    public DateOnly MovedInOn { get; }

    /// <summary>The day the lease actually ended (moved out, ended early or renewed), or null while it runs.</summary>
    public DateOnly? EndedOn { get; private set; }

    /// <summary>Why it ended, such as "the tenant moved out" or "ended by the owner".</summary>
    public string? EndReason { get; private set; }

    /// <summary>How the first part-month is invoiced for this lease, or null to follow the area (ADR-13).</summary>
    public FirstInvoice? FirstInvoice { get; }

    /// <summary>The part of the deposit given back at move-out, or null until it is recorded (ADR-18).</summary>
    public DepositReturn? DepositReturn { get; private set; }

    /// <summary>True until the lease ends.</summary>
    public bool IsActive => EndedOn is null;

    /// <summary>A lease is kept by the owner and by every tenant on it.</summary>
    protected override int MaxHolders => int.MaxValue;

    /// <summary>End the lease: a move-out, an early end by either side, or before a renewal. The next invoice is the final one.</summary>
    /// <param name="endedOn">The last day of the lease.</param>
    /// <param name="reason">Why it ended; required.</param>
    public void End(DateOnly endedOn, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!IsActive)
        {
            throw new RoomException(RoomException.LeaseAlreadyEnded, $"The lease of {Renter.Name} ended on {EndedOn}.");
        }

        if (endedOn < MovedInOn)
        {
            throw new RoomException(RoomException.LeaseEndsBeforeStart, $"A lease cannot end before the move-in on {MovedInOn}.");
        }

        EndedOn = endedOn;
        EndReason = reason.Trim();
    }

    /// <summary>
    /// Record what was given back from the deposit after the lease ended. Paying unpaid invoices from the deposit is done first with
    /// <see cref="Invoice.Pay"/> (fromDeposit); working out the amount is the app's job (ADR-18).
    /// </summary>
    /// <param name="amount">The amount given back, 0 to the deposit.</param>
    /// <param name="returnedOn">The day it was given back.</param>
    public void ReturnDeposit(decimal amount, DateOnly returnedOn)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(amount, Deposit);
        if (IsActive)
        {
            throw new RoomException(RoomException.LeaseNotEnded);
        }

        if (DepositReturn is not null)
        {
            throw new RoomException(RoomException.DepositAlreadyReturned, $"{DepositReturn.Amount} was given back on {DepositReturn.ReturnedOn}.");
        }

        DepositReturn = new DepositReturn(amount, returnedOn);
    }

    internal void LetRoom(Guid roomId)
    {
        if (RoomId is not null)
        {
            throw new RoomException(RoomException.LeaseAlreadySigned);
        }

        RoomId = roomId;
    }
}
