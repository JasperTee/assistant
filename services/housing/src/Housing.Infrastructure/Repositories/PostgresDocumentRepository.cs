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
}
