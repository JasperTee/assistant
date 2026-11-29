namespace Housing.Domain.Models;

/// <summary>What happens to the first part-month when a tenant moves in mid-month.</summary>
public enum FirstInvoice
{
    /// <summary>An invoice is made at move-in for the days left in that month.</summary>
    IssueAtOnce,

    /// <summary>Those days go onto the next regular invoice.</summary>
    NextPeriod,
}
