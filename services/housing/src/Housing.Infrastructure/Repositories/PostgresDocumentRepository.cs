namespace Housing.Infrastructure.Repositories;

/// <summary>Documents in PostgreSQL that the owner or one of the owner's people keeps.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresDocumentRepository(HousingDbContext db) : IDocumentRepository
{
    /// <inheritdoc/>
    public Task<TDocument?> FindAsync<TDocument>(Guid ownerId, Guid documentId, CancellationToken cancellationToken)
        where TDocument : Document =>
        db.Documents.OfType<TDocument>().Include(document => document.Files)
            .SingleOrDefaultAsync(
                document => document.Id == documentId
                    && EF.Property<List<Person>>(document, "_holders").Any(holder => EF.Property<Guid>(holder, "OwnerId") == ownerId),
                cancellationToken);

    /// <inheritdoc/>
    public Task<Lease?> FindLastLeaseAsync(Guid roomId, CancellationToken cancellationToken) =>
        db.Documents.OfType<Lease>()
            .Where(lease => lease.RoomId == roomId)
            .OrderBy(lease => lease.EndedOn == null ? 0 : 1)
            .ThenByDescending(lease => lease.EndedOn)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public void Remove(Document document) => db.Documents.Remove(document);
}
