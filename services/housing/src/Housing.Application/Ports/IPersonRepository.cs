namespace Housing.Application.Ports;

/// <summary>Owners and the tenants each owner has added; a tenant belongs to the owner who added them.</summary>
public interface IPersonRepository
{
    /// <summary>Find an owner, without their documents.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The owner, or null if there is none with this id.</returns>
    Task<Owner?> FindOwnerAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Find one of the owner's tenants, with their documents.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The tenant, or null if the owner has none with this id.</returns>
    Task<Tenant?> FindTenantAsync(Guid ownerId, Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Find the owner or one of their tenants, with their documents.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="personId">The owner's own id, or one of their tenants.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The person, or null if it is neither.</returns>
    Task<Person?> FindAsync(Guid ownerId, Guid personId, CancellationToken cancellationToken);

    /// <summary>Find everyone among the owner and their tenants who keeps a document, each with their documents.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The holders; empty if none of them keeps it.</returns>
    Task<IReadOnlyList<Person>> FindHoldersAsync(Guid ownerId, Guid documentId, CancellationToken cancellationToken);

    /// <summary>Whether the owner has any area or any tenant (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if they have either.</returns>
    Task<bool> HasAreasOrTenantsAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The owner's tenants with their documents (leases included) and the documents' files (ADR-45).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The tenants.</returns>
    Task<IReadOnlyList<Tenant>> ListTenantsAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The owner and all their tenants, with their documents (leases included) and the documents' files (ADR-59).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The people; none when the owner is unknown.</returns>
    Task<IReadOnlyList<Person>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Add a new owner; it is stored at the next save.</summary>
    /// <param name="owner">The owner.</param>
    void Add(Owner owner);

    /// <summary>Add a new tenant for an owner; it is stored at the next save.</summary>
    /// <param name="ownerId">The owner who adds them.</param>
    /// <param name="tenant">The tenant.</param>
    void Add(Guid ownerId, Tenant tenant);

    /// <summary>Delete a person who let go of their documents; it is deleted at the next save.</summary>
    /// <param name="person">The owner or tenant.</param>
    void Remove(Person person);

    /// <summary>The owner's tenants who live in no room, signed at least one lease, and whose every lease ended before a day; with their documents and files.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The tenants.</returns>
    Task<IReadOnlyList<Tenant>> FindTenantsGoneBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);
}
