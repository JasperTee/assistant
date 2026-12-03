namespace Housing.Infrastructure.Repositories;

/// <summary>Invoices of the owner's rooms in PostgreSQL.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresInvoiceRepository(HousingDbContext db) : IInvoiceRepository
{
    /// <inheritdoc/>
    public Task<Invoice?> FindAsync(Guid ownerId, string number, CancellationToken cancellationToken) =>
        OfOwner(ownerId).Include(invoice => invoice.Items).SingleOrDefaultAsync(invoice => invoice.Number == number, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> FindDraftsAsync(Guid areaId, int year, int month, CancellationToken cancellationToken) =>
        await (from invoice in db.Invoices.Include(invoice => invoice.Items)
               join room in db.Rooms on invoice.RoomId equals room.Id
               where EF.Property<Guid>(room, "AreaId") == areaId
                   && invoice.Status == InvoiceStatus.Draft && invoice.Year == year && invoice.Month == month
               orderby room.Code
               select invoice).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Invoice>> ListIssuedAsync(Guid ownerId, Guid? areaId, CancellationToken cancellationToken) =>
        await OfOwner(ownerId)
            .Include(invoice => invoice.Items)
            .Where(invoice => invoice.Status == InvoiceStatus.Issued
                && (areaId == null || db.Rooms.Any(room => room.Id == invoice.RoomId && EF.Property<Guid>(room, "AreaId") == areaId)))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public Task<int> CountNumberedAsync(Guid ownerId, int year, int month, CancellationToken cancellationToken) =>
        OfOwner(ownerId).CountAsync(invoice => invoice.Year == year && invoice.Month == month && invoice.Number != null, cancellationToken);

    private IQueryable<Invoice> OfOwner(Guid ownerId) =>
        db.Invoices.Where(invoice => db.Rooms.Any(room => room.Id == invoice.RoomId && EF.Property<Area>(room, "_area").OwnerId == ownerId));
}
