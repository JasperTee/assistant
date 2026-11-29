namespace Housing.Domain.Models;

/// <summary>When an area collects rent.</summary>
public enum RentTiming
{
    /// <summary>At the start of the month, for that month; meters cover the month before.</summary>
    InAdvance,

    /// <summary>On the next month's collection day, for the month just lived.</summary>
    InArrears,
}
