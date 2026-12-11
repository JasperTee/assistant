namespace TelegramApp.Infrastructure.Workbook;

/// <summary>One row of a sheet: a text, a number or a day by its column's name; null for an empty cell.</summary>
/// <param name="Cells">The cells the app writes; the formulas of the sheet are not among them.</param>
internal sealed record SheetRow(IReadOnlyDictionary<string, object?> Cells);
