namespace Housing.Domain.Areas;

/// <summary>A rental contract for one room. The holder signs it and may not live there; a renewal is a new lease (ADR-12).</summary>
public sealed class Lease
{
    internal Lease(
        Guid id,
        Tenant holder,
        DateOnly startOn,
        DateOnly contractEndOn,
        decimal monthlyRentVnd,
        decimal depositVnd,
        Guid? contractDocumentId,
        FirstInvoice? firstInvoice)
    {
        ArgumentNullException.ThrowIfNull(holder);
        if (holder.Phone is null)
        {
            throw new LeaseException(HousingErrorCode.HolderNeedsPhone, $"{holder.Name} needs a phone number to hold a lease.");
        }

        if (contractEndOn <= startOn)
        {
            throw new LeaseException(HousingErrorCode.LeaseEndsBeforeStart, $"The contract must end after it starts on {startOn}.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(monthlyRentVnd);
        ArgumentOutOfRangeException.ThrowIfNegative(depositVnd);
        Id = id;
        Holder = holder;
        StartOn = startOn;
        ContractEndOn = contractEndOn;
        MonthlyRentVnd = monthlyRentVnd;
        DepositVnd = depositVnd;
        ContractDocumentId = contractDocumentId;
        FirstInvoice = firstInvoice;
    }

    /// <summary>The lease's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The person named on the contract.</summary>
    public Tenant Holder { get; }

    /// <summary>The first day of the lease.</summary>
    public DateOnly StartOn { get; }

    /// <summary>The end date written in the contract.</summary>
    public DateOnly ContractEndOn { get; }

    /// <summary>The day the lease actually ended (moved out or renewed), or null while it runs.</summary>
    public DateOnly? EndedOn { get; private set; }

    /// <summary>The monthly rent in VND.</summary>
    public decimal MonthlyRentVnd { get; }

    /// <summary>The deposit paid, in VND.</summary>
    public decimal DepositVnd { get; }

    /// <summary>The signed contract PDF, stored in its own table; null if not uploaded yet.</summary>
    public Guid? ContractDocumentId { get; }

    /// <summary>How the first part-month is invoiced for this lease, or null to follow the area (ADR-13).</summary>
    public FirstInvoice? FirstInvoice { get; }

    /// <summary>True until the lease ends.</summary>
    public bool IsActive => EndedOn is null;

    internal void End(DateOnly endedOn)
    {
        if (!IsActive)
        {
            throw new LeaseException(HousingErrorCode.LeaseAlreadyEnded, $"The lease of {Holder.Name} has already ended.");
        }

        if (endedOn < StartOn)
        {
            throw new LeaseException(HousingErrorCode.LeaseEndsBeforeStart, $"A lease cannot end before it starts on {StartOn}.");
        }

        EndedOn = endedOn;
    }
}
