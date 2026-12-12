namespace TelegramApp.Application.Ports;

/// <summary>The owner's one Excel workbook, in a folder of their own (ADR-62).</summary>
public interface IWorkbook
{
    /// <summary>Read it and find what the owner changed; when there is nothing to save, bring it up to date.</summary>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>What came of it.</returns>
    Task<WorkbookCheck> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Save the changes found, in order, stopping at the first the housing service refuses; then bring it up to date.</summary>
    /// <param name="check">What <see cref="CheckAsync"/> found, with <see cref="WorkbookAnswer.Changes"/>.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <returns>What came of it.</returns>
    Task<WorkbookSaved> SaveAsync(WorkbookCheck check, CancellationToken cancellationToken);
}
