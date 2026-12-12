namespace TelegramApp.Application.Ports;

/// <summary>What came of reading the owner's workbook, or of saving what it holds.</summary>
public enum WorkbookAnswer
{
    /// <summary>It is not in its folder.</summary>
    Missing,

    /// <summary>It is open in Excel; nothing was read or saved.</summary>
    Open,

    /// <summary>Some cells must be fixed before anything can be saved.</summary>
    Problems,

    /// <summary>It holds changes that wait for the owner's button.</summary>
    Changes,

    /// <summary>It now shows everything the housing service keeps.</summary>
    Written,

    /// <summary>Nothing more to save, but sheets that are not read yet were changed, so it was left as it is.</summary>
    OtherSheets,

    /// <summary>It changed after the changes were listed; nothing was saved.</summary>
    ChangedSince,

    /// <summary>The housing service refused a change; the ones before it are saved.</summary>
    Refused,
}
