namespace Housing.Domain.Models;

/// <summary>A rental contract between the owner and one tenant for one room.</summary>
public sealed class Lease
{
    internal Lease(Guid id, Tenant tenant, DateOnly startOn, decimal monthlyRentVnd, decimal depositVnd, Guid? contractDocumentId)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentOutOfRangeException.ThrowIfNegative(monthlyRentVnd);
        ArgumentOutOfRangeException.ThrowIfNegative(depositVnd);
        Id = id;
        Tenant = tenant;
        StartOn = startOn;
        MonthlyRentVnd = monthlyRentVnd;
        DepositVnd = depositVnd;
        ContractDocumentId = contractDocumentId;
    }

    /// <summary>The lease's id.</summary>
    public Guid Id { get; }

    /// <summary>The tenant who rents the room.</summary>
    public Tenant Tenant { get; }

    /// <summary>The day the tenant moved in.</summary>
    public DateOnly StartOn { get; }

    /// <summary>The day the tenant moved out, or null while they still live there.</summary>
    public DateOnly? EndOn { get; private set; }

    /// <summary>The monthly rent in VND.</summary>
    public decimal MonthlyRentVnd { get; }

    /// <summary>The deposit the tenant paid, in VND.</summary>
    public decimal DepositVnd { get; }

    /// <summary>The signed contract PDF, stored in its own table; null if not uploaded yet (ADR-10).</summary>
    public Guid? ContractDocumentId { get; }

    /// <summary>True while the tenant still lives there.</summary>
    public bool IsActive => EndOn is null;

    internal void End(DateOnly endOn)
    {
        if (EndOn is not null)
        {
            throw new InvalidOperationException("The lease has already ended.");
        }

        if (endOn < StartOn)
        {
            throw new ArgumentOutOfRangeException(nameof(endOn), endOn, "A lease cannot end before it starts.");
        }

        EndOn = endOn;
    }
}
