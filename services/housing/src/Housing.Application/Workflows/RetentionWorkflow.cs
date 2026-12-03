namespace Housing.Application.Workflows;

/// <summary>
/// Keeps an owner's data two years at most (ADR-43): the app runs <see cref="PurgeAsync"/> once a month. What is still owed is kept,
/// however old. The database backups are kept 30 days, so what is purged is gone from them within a month.
/// </summary>
/// <param name="data">The owner's data older than two years.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves the deletions.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class RetentionWorkflow(
    IRetentionRepository data,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider time) : HousingService(auditLog, unitOfWork, time)
{
    /// <summary>
    /// Delete what an owner finished with more than two years ago, all in one save:
    /// <list type="bullet">
    /// <item>invoices whose period ended before then and that are paid in full or voided, with their items and payments; one still
    /// owed is kept, and so is a draft;</item>
    /// <item>charges cancelled on a room's tab and added before then;</item>
    /// <item>meter readings older than that, keeping the newest of them as where the next usage starts; meters retired before
    /// then;</item>
    /// <item>leases that ended before then, and tenants who live nowhere and whose every lease ended before then, with their
    /// papers;</item>
    /// <item>rooms removed before then that owe nothing and have nothing on their tab, with their invoices; areas removed before then
    /// once all their rooms go;</item>
    /// <item>audit lines older than that.</item>
    /// </list>
    /// The paths of the deleted files are returned so the app deletes every copy (server, backup, cloud) at the same time.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="today">The day it runs; data older than two years before it goes.</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>What was deleted and the files to delete.</returns>
    public async Task<Purge> PurgeAsync(Guid ownerId, DateOnly today, CancellationToken cancellationToken)
    {
        DateOnly cutOff = today.AddYears(-2);
        List<string> files = new List<string>();

        int invoices = 0;
        foreach (Invoice invoice in await data.FindInvoicesEndedBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            if (invoice.Status == InvoiceStatus.Voided || invoice.IsPaid)
            {
                data.Remove(invoice);
                invoices++;
            }
        }

        foreach (Charge charge in await data.FindCancelledChargesBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            data.Remove(charge);
        }

        foreach (Meter meter in await data.FindMetersAsync(ownerId, cancellationToken))
        {
            if (meter.RetiredOn < cutOff)
            {
                data.Remove(meter);
            }
            else
            {
                meter.ForgetReadingsBefore(cutOff);
            }
        }

        // tenants first: letting go of their papers unlinks them from their leases too
        IReadOnlyList<Tenant> tenants = await data.FindTenantsGoneBeforeAsync(ownerId, cutOff, cancellationToken);
        foreach (Tenant tenant in tenants)
        {
            foreach (Document document in tenant.Remove())
            {
                Forget(document, files);
            }

            data.Remove(tenant);
        }

        IReadOnlyList<Lease> leases = await data.FindLeasesEndedBeforeAsync(ownerId, cutOff, cancellationToken);
        foreach (Lease lease in leases)
        {
            Forget(lease, files);
        }

        HashSet<Guid> rooms = new HashSet<Guid>();
        foreach (Room room in await data.FindRoomsRemovedBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            if (room.Owed == 0 && room.Tab.Count == 0)
            {
                data.Remove(room);
                rooms.Add(room.Id);
            }
        }

        int areas = 0;
        foreach (Area area in await data.FindAreasRemovedBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            if (area.Rooms.All(room => rooms.Contains(room.Id)))
            {
                data.Remove(area);
                areas++;
            }
        }

        foreach (AuditEntry entry in await data.FindAuditBeforeAsync(ownerId, new DateTimeOffset(cutOff, TimeOnly.MinValue, TimeSpan.Zero), cancellationToken))
        {
            data.Remove(entry);
        }

        Audit(ownerId, ownerId);
        await SaveAsync(cancellationToken);
        return new Purge(invoices, rooms.Count, areas, tenants.Count, leases.Count, files);
    }

    // delete a document and note the paths of every copy of its files
    private void Forget(Document document, List<string> files)
    {
        files.AddRange(document.Files.SelectMany(file => file.Locations).Select(location => location.Path));
        data.Remove(document);
    }
}
