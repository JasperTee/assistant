namespace Housing.Domain.Models;

/// <summary>Why a meter was read.</summary>
public enum ReadingReason
{
    /// <summary>The regular reading at the end of the month.</summary>
    Monthly,

    /// <summary>Read on the day a tenant moves in; their usage starts here.</summary>
    MoveIn,

    /// <summary>Read on the day a tenant moves out; their usage ends here.</summary>
    MoveOut,
}
