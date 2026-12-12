namespace TelegramApp.Application.Ports;

/// <summary>One change the owner made in the workbook, waiting for their button.</summary>
/// <param name="Line">What it is, for the list.</param>
/// <param name="IsRemoval">True when it takes something away: it stands apart at the top of the list.</param>
/// <param name="SaveAsync">Saves it in the housing service.</param>
public sealed record WorkbookChange(Phrase Line, bool IsRemoval, Func<CancellationToken, Task> SaveAsync);
