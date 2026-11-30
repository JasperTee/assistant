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

    /// <summary>Add a new owner; it is stored at the next save.</summary>
    /// <param name="owner">The owner.</param>
    void Add(Owner owner);

    /// <summary>Add a new tenant for an owner; it is stored at the next save.</summary>
    /// <param name="ownerId">The owner who adds them.</param>
    /// <param name="tenant">The tenant.</param>
    void Add(Guid ownerId, Tenant tenant);
}
