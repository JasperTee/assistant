namespace Housing.Application.Ports;

/// <summary>Invoices of the owner's rooms.</summary>
public interface IInvoiceRepository
{
    /// <summary>Find one of the owner's invoices, with its items and payments.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoice, or null if the owner has none with this id.</returns>
    Task<Invoice?> FindAsync(Guid ownerId, Guid invoiceId, CancellationToken cancellationToken);

    /// <summary>How many of the owner's invoices for a month have a number already (issued or voided), to number the next one.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="year">The invoice year.</param>
    /// <param name="month">The invoice month.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The count.</returns>
    Task<int> CountNumberedAsync(Guid ownerId, int year, int month, CancellationToken cancellationToken);
}
