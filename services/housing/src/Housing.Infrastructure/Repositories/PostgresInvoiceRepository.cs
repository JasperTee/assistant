namespace Housing.Infrastructure.Repositories;

/// <summary>Invoices of the owner's rooms in PostgreSQL.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresInvoiceRepository(HousingDbContext db) : IInvoiceRepository
{
    /// <inheritdoc/>
    public Task<Invoice?> FindAsync(Guid ownerId, string number, CancellationToken cancellationToken) =>
        db.Invoices.Of(db, ownerId).Include(invoice => invoice.Items).SingleOrDefaultAsync(invoice => invoice.Number == number, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> FindDraftsAsync(Guid areaId, int year, int month, CancellationToken cancellationToken) =>
        await (from invoice in db.Invoices.Include(invoice => invoice.Items)
               join room in db.Rooms on invoice.RoomId equals room.Id
               where EF.Property<Guid>(room, "AreaId") == areaId
                   && invoice.Status == InvoiceStatus.Draft && invoice.Year == year && invoice.Month == month
               orderby room.Code
               select invoice).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> ListUnpaidAsync(Guid ownerId, Guid? areaId, DateOnly? overdueOn, CancellationToken cancellationToken) =>
        await db.Invoices.Of(db, ownerId)
            .Include(invoice => invoice.Items)
            .Where(invoice => invoice.Status == InvoiceStatus.Issued
                && invoice.Items.Sum(item => item.Amount) != invoice.Payments.Sum(payment => payment.Amount)
                && (overdueOn == null || invoice.DueOn < overdueOn)
                && (areaId == null || db.Rooms.Any(room => room.Id == invoice.RoomId && EF.Property<Guid>(room, "AreaId") == areaId)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<int> CountNumberedAsync(Guid ownerId, int year, int month, CancellationToken cancellationToken) =>
        db.Invoices.Of(db, ownerId).CountAsync(invoice => invoice.Year == year && invoice.Month == month && invoice.Number != null, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> FindEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken)
    {
        // a period starting in the cut-off month or later cannot have ended before it; the rest is worked out with each area's collection day
        List<Period> candidates = await (
            from invoice in db.Invoices
            join room in db.Rooms.Of(ownerId) on invoice.RoomId equals room.Id
            where invoice.Status != InvoiceStatus.Draft
                && (invoice.Year < day.Year || (invoice.Year == day.Year && invoice.Month <= day.Month))
            select new Period(invoice.Id, invoice.Year, invoice.Month, EF.Property<Area>(room, "_area").CollectionDay))
            .ToListAsync(cancellationToken);
        List<Guid> ended = candidates
            .Where(item => new DateOnly(item.Year, item.Month, item.CollectionDay).AddMonths(1).AddDays(-1) < day)
            .Select(item => item.Id)
            .ToList();
        return await db.Invoices.Include(invoice => invoice.Items).Where(invoice => ended.Contains(invoice.Id)).ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public void Remove(Invoice invoice) => db.Invoices.Remove(invoice);

    // an invoice's period, with the collection day of its area
    private sealed record Period(Guid Id, int Year, int Month, int CollectionDay);
}
