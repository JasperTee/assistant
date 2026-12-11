namespace Housing.Application.Ports;

/// <summary>An owner's areas. An area comes with its charge types, never with all its rooms.</summary>
public interface IAreaRepository
{
    /// <summary>Whether one of the owner's areas in use already has this code (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="code">The code, in capitals.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if the code is taken.</returns>
    Task<bool> CodeInUseAsync(Guid ownerId, string code, CancellationToken cancellationToken);

    /// <summary>Find one of the owner's areas in use by its code.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="code">The area's code, in capitals, such as "AT1".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area with its charge types, or null if the owner has no area in use with this code.</returns>
    Task<Area?> FindAsync(Guid ownerId, string code, CancellationToken cancellationToken);

    /// <summary>The owner's areas in use, with their charge types, ordered by code (ADR-45).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The areas.</returns>
    Task<IReadOnlyList<Area>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>All the owner's areas, removed ones included, with their charge types, ordered by code (ADR-59).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The areas.</returns>
    Task<IReadOnlyList<Area>> ListAllAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Whether a meter of any room measures the charge type, or a charge of it waits on a tab or a draft (ADR-39).</summary>
    /// <param name="chargeTypeId">The charge type, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if the type is still in use.</returns>
    Task<bool> ChargeTypeInUseAsync(Guid chargeTypeId, CancellationToken cancellationToken);

    /// <summary>Add a new area; it is stored at the next save.</summary>
    /// <param name="area">The area.</param>
    void Add(Area area);

    /// <summary>The owner's areas removed before a day, with their charge types and all their rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The areas.</returns>
    Task<IReadOnlyList<Area>> FindRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>Delete a removed area with its charge types; its rooms must be deleted too.</summary>
    /// <param name="area">The area.</param>
    void Remove(Area area);
}
