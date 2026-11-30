namespace Housing.Infrastructure.Repositories;

/// <summary>Invoices of the owner's rooms in PostgreSQL.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresInvoiceRepository(HousingDbContext db) : IInvoiceRepository
{
    /// <inheritdoc/>
    public Task<Invoice?> FindAsync(Guid ownerId, Guid invoiceId, CancellationToken cancellationToken) =>
        OfOwner(ownerId).Include(invoice => invoice.Items).SingleOrDefaultAsync(invoice => invoice.Id == invoiceId, cancellationToken);

    /// <inheritdoc/>
    public Task<int> CountNumberedAsync(Guid ownerId, int year, int month, CancellationToken cancellationToken) =>
        OfOwner(ownerId).CountAsync(invoice => invoice.Year == year && invoice.Month == month && invoice.Number != null, cancellationToken);

    private IQueryable<Invoice> OfOwner(Guid ownerId) =>
        db.Invoices.Where(invoice => db.Rooms.Any(room => room.Id == invoice.RoomId && EF.Property<Area>(room, "_area").OwnerId == ownerId));
}
