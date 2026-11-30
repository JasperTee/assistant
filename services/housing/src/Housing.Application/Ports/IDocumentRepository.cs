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
}
