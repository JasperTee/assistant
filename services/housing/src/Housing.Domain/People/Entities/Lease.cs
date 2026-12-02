namespace Housing.Domain.People.Entities;

/// <summary>
/// A rental contract: the electronic copy of the paper, kept by the owner and by every tenant on it (ADR-20), plus what happened
/// after signing (the day it really ended, the deposit given back). It is only the paper: invoices read the rent from the room and
/// the days from what the app asks for (ADR-26). A renewal is a new lease.
/// </summary>
public sealed class Lease : Document
{
    /// <summary>Copy a contract from the paper; <see cref="Owner.SignLease"/> then attaches it to its room and its people.</summary>
    /// <param name="id">The lease's id.</param>
    /// <param name="number">The contract number, such as "L-2026-012".</param>
    /// <param name="signedOn">The day it was signed.</param>
    /// <param name="landlord">The landlord as written (party A).</param>
    /// <param name="renter">The renter as written (party B).</param>
    /// <param name="premises">The room and address as written, such as "Room 2, 12 Riverside Street".</param>
    /// <param name="startOn">The first day written in the contract.</param>
    /// <param name="contractEndOn">The last day written in the contract; after the first day.</param>
    /// <param name="monthlyRent">The monthly rent.</param>
    /// <param name="deposit">The deposit.</param>
    /// <param name="paymentDay">The day of the month rent is paid, if written.</param>
    /// <param name="maxOccupants">The most people allowed to live there, if written.</param>
    /// <param name="terms">Any other terms, as free text.</param>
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
        string? terms = null)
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

    /// <summary>The landlord as written (party A).</summary>
    public LeaseParty Landlord { get; }

    /// <summary>The renter as written (party B).</summary>
    public LeaseParty Renter { get; }

    /// <summary>The room and address as written.</summary>
    public string Premises { get; }

    /// <summary>The first day written in the contract.</summary>
    public DateOnly StartOn { get; }

    /// <summary>The last day written in the contract.</summary>
    public DateOnly ContractEndOn { get; }

    /// <summary>The monthly rent written in the contract; the room's rent is what invoices use.</summary>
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


    /// <summary>The day the lease actually ended (moved out, ended early or renewed), or null while it runs.</summary>
    public DateOnly? EndedOn { get; private set; }

    /// <summary>Why it ended, such as "the tenant moved out" or "ended by the owner".</summary>
    public string? EndReason { get; private set; }



    /// <summary>True until the lease ends.</summary>
    public bool IsActive => EndedOn is null;

    /// <summary>A lease is kept by the owner and by every tenant on it.</summary>
    protected override int MaxHolders => int.MaxValue;

    /// <summary>End the lease: a move-out, an early end by either side, or before a renewal.</summary>
    /// <param name="endedOn">The last day of the lease.</param>
    /// <param name="reason">Why it ended; required.</param>
    public void End(DateOnly endedOn, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (!IsActive)
        {
            throw new RoomException(RoomException.LeaseAlreadyEnded, $"The lease of {Renter.LastName} {Renter.FirstName} ended on {EndedOn}.");
        }

        if (endedOn < StartOn)
        {
            throw new RoomException(RoomException.LeaseEndsBeforeStart, $"A lease cannot end before it starts on {StartOn}.");
        }

        EndedOn = endedOn;
        EndReason = reason.Trim();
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
