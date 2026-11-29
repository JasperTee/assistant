namespace Housing.Domain.Models;

/// <summary>How a meter shared by several rooms splits its usage.</summary>
public enum SplitMode
{
    /// <summary>Each room gets the same share.</summary>
    Equal,

    /// <summary>Each room's share follows its number of residents on the invoice date.</summary>
    ByResidents,
}
