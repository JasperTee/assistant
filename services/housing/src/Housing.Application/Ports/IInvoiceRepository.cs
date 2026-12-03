namespace Housing.Application.Ports;

/// <summary>Invoices of the owner's rooms.</summary>
public interface IInvoiceRepository
{
    /// <summary>Find one of the owner's issued or voided invoices by its number, with its items and payments (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The invoice's number, such as "2026-11-001".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoice, or null if the owner has none with this number.</returns>
    Task<Invoice?> FindAsync(Guid ownerId, string number, CancellationToken cancellationToken);

    /// <summary>The drafts of an area's rooms for one period, with their items, ordered by room code (ADR-42).</summary>
    /// <param name="areaId">The area, already found for the owner.</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The drafts.</returns>
    Task<IReadOnlyList<Invoice>> FindDraftsAsync(Guid areaId, int year, int month, CancellationToken cancellationToken);

    /// <summary>
    /// The owner's issued invoices with something left to pay (either way), with their items and payments (ADR-45); the database
    /// leaves out the paid ones, so the answer does not grow with years of paid invoices.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area, or null for every area.</param>
    /// <param name="overdueOn">Only the invoices due before this day, or null for all.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoices.</returns>
    Task<IReadOnlyList<Invoice>> ListUnpaidAsync(Guid ownerId, Guid? areaId, DateOnly? overdueOn, CancellationToken cancellationToken);

    /// <summary>How many of the owner's invoices for a month have a number already (issued or voided), to number the next one.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="year">The invoice year.</param>
    /// <param name="month">The invoice month.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The count.</returns>
    Task<int> CountNumberedAsync(Guid ownerId, int year, int month, CancellationToken cancellationToken);

    /// <summary>The owner's issued and voided invoices whose period ended before a day, with their items and payments.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoices.</returns>
    Task<IReadOnlyList<Invoice>> FindEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>Delete an invoice with its items and payments.</summary>
    /// <param name="invoice">The invoice.</param>
    void Remove(Invoice invoice);
}
