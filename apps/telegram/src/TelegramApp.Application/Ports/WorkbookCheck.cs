namespace TelegramApp.Application.Ports;

/// <summary>The owner's workbook, read.</summary>
/// <param name="Answer">What came of it.</param>
/// <param name="Problems">The cells to fix first, with <see cref="WorkbookAnswer.Problems"/>.</param>
/// <param name="Changes">The changes, in the order they are saved, with <see cref="WorkbookAnswer.Changes"/>.</param>
/// <param name="Fingerprint">The file as it was read: it is saved only while it is still the same.</param>
public sealed record WorkbookCheck(WorkbookAnswer Answer, IReadOnlyList<Phrase> Problems, IReadOnlyList<WorkbookChange> Changes, IReadOnlyList<byte> Fingerprint);
