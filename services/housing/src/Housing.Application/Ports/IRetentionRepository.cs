namespace Housing.Application.Ports;

/// <summary>
/// What an owner's data holds that is older than the two years it is kept (ADR-43). Each method finds one kind; the workflow decides
/// what goes and removes it here, and everything is deleted at the next save.
/// </summary>
public interface IRetentionRepository
{
    /// <summary>The owner's issued and voided invoices whose period ended before a day, with their items and payments.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoices.</returns>
    Task<IReadOnlyList<Invoice>> FindInvoicesEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The owner's charges added before a day and cancelled while on a room's tab, never on an invoice.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The charges.</returns>
    Task<IReadOnlyList<Charge>> FindCancelledChargesBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>Every meter of the owner's rooms in use, with its readings.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The meters.</returns>
    Task<IReadOnlyList<Meter>> FindMetersAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The owner's leases that ended before a day, with their files.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The leases.</returns>
    Task<IReadOnlyList<Lease>> FindLeasesEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The owner's tenants who live in no room, signed at least one lease, and whose every lease ended before a day; with their documents and files.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The tenants.</returns>
    Task<IReadOnlyList<Tenant>> FindTenantsGoneBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The owner's rooms removed before a day with no lease in force or ended after it; with their invoices (items, payments) and every charge of their tab.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rooms.</returns>
    Task<IReadOnlyList<Room>> FindRoomsRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The owner's areas removed before a day, with their charge types and all their rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The areas.</returns>
    Task<IReadOnlyList<Area>> FindAreasRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The owner's audit lines written before a moment.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="at">The cut-off moment.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The audit lines.</returns>
    Task<IReadOnlyList<AuditEntry>> FindAuditBeforeAsync(Guid ownerId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Delete an invoice with its items and payments.</summary>
    /// <param name="invoice">The invoice.</param>
    void Remove(Invoice invoice);

    /// <summary>Delete a charge.</summary>
    /// <param name="charge">The charge.</param>
    void Remove(Charge charge);

    /// <summary>Delete a retired meter with its readings.</summary>
    /// <param name="meter">The meter.</param>
    void Remove(Meter meter);

    /// <summary>Delete a document with its files and the links to its holders.</summary>
    /// <param name="document">The document.</param>
    void Remove(Document document);

    /// <summary>Delete a tenant whose documents were let go (<see cref="Tenant.Remove"/>).</summary>
    /// <param name="tenant">The tenant.</param>
    void Remove(Tenant tenant);

    /// <summary>Delete a removed room with its invoices and every charge of its tab.</summary>
    /// <param name="room">A room found with <see cref="FindRoomsRemovedBeforeAsync"/>.</param>
    void Remove(Room room);

    /// <summary>Delete a removed area with its charge types; its rooms must be deleted too.</summary>
    /// <param name="area">The area.</param>
    void Remove(Area area);

    /// <summary>Delete an audit line.</summary>
    /// <param name="entry">The audit line.</param>
    void Remove(AuditEntry entry);
}
