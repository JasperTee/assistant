namespace Housing.Application.Ports;

/// <summary>An owner's areas. An area comes with its charge types and its meters (with their readings), never with all its rooms.</summary>
public interface IAreaRepository
{
    /// <summary>Whether the owner already has an area with this name (case does not matter).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if the name is taken.</returns>
    Task<bool> NameExistsAsync(Guid ownerId, string name, CancellationToken cancellationToken);

    /// <summary>Find one of the owner's areas.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area with its charge types and meters, or null if the owner has none with this id.</returns>
    Task<Area?> FindAsync(Guid ownerId, Guid areaId, CancellationToken cancellationToken);

    /// <summary>Find the owner's area that has a charge type.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="chargeTypeId">The charge type.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area with its charge types and meters, or null if none of the owner's areas has this charge type.</returns>
    Task<Area?> FindByChargeTypeAsync(Guid ownerId, Guid chargeTypeId, CancellationToken cancellationToken);

    /// <summary>Find the owner's area that has a meter.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="meterId">The meter.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area with its charge types and meters, or null if none of the owner's areas has this meter.</returns>
    Task<Area?> FindByMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken);

    /// <summary>Add a new area; it is stored at the next save.</summary>
    /// <param name="area">The area.</param>
    void Add(Area area);
}
