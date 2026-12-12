namespace TelegramApp.Application.Ports;

/// <summary>What came of saving the changes of a workbook.</summary>
/// <param name="Answer">Written, other sheets, changed since, open or refused.</param>
/// <param name="SavedCount">How many changes were saved.</param>
/// <param name="Reason">With <see cref="WorkbookAnswer.Refused"/>, the housing service's reason, in English.</param>
public sealed record WorkbookSaved(WorkbookAnswer Answer, int SavedCount, string? Reason = null);
