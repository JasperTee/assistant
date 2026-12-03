namespace Housing.Application.Ports;

/// <summary>Documents kept by an owner or by the owner's tenants, leases included.</summary>
public interface IDocumentRepository
{
    /// <summary>Find a document of one kind that the owner or one of their tenants keeps, with its files.</summary>
    /// <typeparam name="TDocument">The kind: <see cref="Lease"/>, <see cref="ContactDetail"/>, or <see cref="Document"/> for any.</typeparam>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The document, or null if there is none of this kind with this id.</returns>
    Task<TDocument?> FindAsync<TDocument>(Guid ownerId, Guid documentId, CancellationToken cancellationToken)
        where TDocument : Document;

    /// <summary>Find a room's last lease: the one in force, or else the one that ended last (ADR-32).</summary>
    /// <param name="roomId">The room, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The lease, or null if the room has never been let.</returns>
    Task<Lease?> FindLastLeaseAsync(Guid roomId, CancellationToken cancellationToken);

    /// <summary>Delete a document nobody keeps any more, with its files; it is deleted at the next save.</summary>
    /// <param name="document">The document.</param>
    void Remove(Document document);

    /// <summary>The owner's leases that ended before a day, with their files.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The leases.</returns>
    Task<IReadOnlyList<Lease>> FindLeasesEndedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);
}
