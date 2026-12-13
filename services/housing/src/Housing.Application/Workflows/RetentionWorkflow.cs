namespace Housing.Application.Workflows;

/// <summary>
/// Keeps an owner's data two years at most (ADR-43): the app runs <see cref="PurgeAsync"/> once a month. What is still owed is kept,
/// however old. The database backups are kept 30 days, so what is purged is gone from them within a month.
/// </summary>
/// <param name="areas">The owner's areas.</param>
/// <param name="rooms">The owner's rooms.</param>
/// <param name="invoices">The owner's invoices.</param>
/// <param name="people">Owners and tenants.</param>
/// <param name="documents">Documents, leases included.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves the deletions.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class RetentionWorkflow(
    IAreaRepository areas,
    IRoomRepository rooms,
    IInvoiceRepository invoices,
    IPersonRepository people,
    IDocumentRepository documents,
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
    /// The paths of the deleted files, and of the images of the deleted invoices, are returned so the app deletes every copy (server, backup, cloud) at the same time.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="today">The day it runs; data older than two years before it goes.</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>What was deleted and the files to delete.</returns>
    public async Task<Purge> PurgeAsync(Guid ownerId, DateOnly today, CancellationToken cancellationToken)
    {
        DateOnly cutOff = today.AddYears(-2);
        List<string> files = new List<string>();
        List<string> images = new List<string>();

        int invoiceCount = 0;
        foreach (Invoice invoice in await invoices.FindEndedBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            if (invoice.Status == InvoiceStatus.Voided || invoice.IsPaid)
            {
                invoices.Remove(invoice);
                Forget(invoice, images);
                invoiceCount++;
            }
        }

        foreach (Charge charge in await rooms.FindCancelledChargesBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            rooms.Remove(charge);
        }

        foreach (Meter meter in await rooms.ListMetersAsync(ownerId, cancellationToken))
        {
            if (meter.RetiredOn < cutOff)
            {
                rooms.Remove(meter);
            }
            else
            {
                meter.ForgetReadingsBefore(cutOff);
            }
        }

        // tenants first: letting go of their papers unlinks them from their leases too
        IReadOnlyList<Tenant> tenants = await people.FindTenantsGoneBeforeAsync(ownerId, cutOff, cancellationToken);
        foreach (Tenant tenant in tenants)
        {
            foreach (Document document in tenant.Remove())
            {
                Forget(document, files);
            }

            people.Remove(tenant);
        }

        IReadOnlyList<Lease> leases = await documents.FindLeasesEndedBeforeAsync(ownerId, cutOff, cancellationToken);
        foreach (Lease lease in leases)
        {
            Forget(lease, files);
        }

        HashSet<Guid> purged = new HashSet<Guid>();
        foreach (Room room in await rooms.FindRemovedBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            // each invoice on its own: two balances that cancel out are still owed
            if (room.Tab.Count == 0 && room.Invoices.All(invoice => invoice.Status != InvoiceStatus.Issued || invoice.IsPaid))
            {
                rooms.Remove(room);
                purged.Add(room.Id);
                foreach (Invoice invoice in room.Invoices)
                {
                    Forget(invoice, images);
                }
            }
        }

        int areaCount = 0;
        foreach (Area area in await areas.FindRemovedBeforeAsync(ownerId, cutOff, cancellationToken))
        {
            if (area.Rooms.All(room => purged.Contains(room.Id)))
            {
                areas.Remove(area);
                areaCount++;
            }
        }

        foreach (AuditEntry entry in await AuditLog.FindBeforeAsync(ownerId, new DateTimeOffset(cutOff, TimeOnly.MinValue, TimeSpan.Zero), cancellationToken))
        {
            AuditLog.Remove(entry);
        }

        Audit(ownerId, ownerId);
        await SaveAsync(cancellationToken);
        return new Purge(invoiceCount, purged.Count, areaCount, tenants.Count, leases.Count, files, images);
    }

    // note where the app keeps the image of an invoice that goes: "path/file_name"
    private static void Forget(Invoice invoice, List<string> images)
    {
        if (invoice.ImageFileName is not null && invoice.ImagePath is not null && !images.Contains($"{invoice.ImagePath}/{invoice.ImageFileName}"))
        {
            images.Add($"{invoice.ImagePath}/{invoice.ImageFileName}");
        }
    }

    // delete a document and note the paths of every copy of its files
    private void Forget(Document document, List<string> files)
    {
        files.AddRange(document.Files.SelectMany(file => file.Locations).Select(location => location.Path));
        documents.Remove(document);
    }
}
