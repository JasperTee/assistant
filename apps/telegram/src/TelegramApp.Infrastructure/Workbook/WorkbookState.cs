namespace TelegramApp.Infrastructure.Workbook;

/// <summary>What came of bringing the workbook up to date.</summary>
public enum WorkbookState
{
    /// <summary>It shows what the housing service keeps.</summary>
    Written,

    /// <summary>It is open in Excel; nothing was written.</summary>
    Open,

    /// <summary>The owner changed something that is not saved in the housing service yet; nothing was written.</summary>
    Changed,

    /// <summary>It is not in its folder.</summary>
    Missing,
}
