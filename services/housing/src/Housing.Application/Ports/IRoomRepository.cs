namespace Housing.Application.Ports;

/// <summary>
/// An owner's rooms. A room comes with its area (charge types) and its meters (with their readings); the <c>Load…</c> methods add what one command
/// needs on top, so a command never loads more than it uses (ADR-23).
/// </summary>
public interface IRoomRepository
{
    /// <summary>Whether the area already has a room with this name (case does not matter).</summary>
    /// <param name="areaId">The area.</param>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if the name is taken.</returns>
    Task<bool> NameExistsAsync(Guid areaId, string name, CancellationToken cancellationToken);

    /// <summary>Whether the area has a room that is not removed (ADR-39).</summary>
    /// <param name="areaId">The area, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if a room is still in use.</returns>
    Task<bool> AnyInUseAsync(Guid areaId, CancellationToken cancellationToken);

    /// <summary>Find one of the owner's rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room with its area and meters, or null if the owner has none with this id.</returns>
    Task<Room?> FindAsync(Guid ownerId, Guid roomId, CancellationToken cancellationToken);

    /// <summary>Load the people living in the room.</summary>
    /// <param name="room">A room found with <see cref="FindAsync"/>.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the residents are loaded.</returns>
    Task LoadResidentsAsync(Room room, CancellationToken cancellationToken);

    /// <summary>Load the room's tab: the owner's items on the tab or on a draft, and the drafts they are on.</summary>
    /// <param name="room">A room found with <see cref="FindAsync"/>.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the tab is loaded.</returns>
    Task LoadTabAsync(Room room, CancellationToken cancellationToken);

    /// <summary>
    /// Load what <see cref="Room.CreateInvoice"/> needs: the room's residents and tab, and its invoices that are not voided (with
    /// their items and payments).
    /// </summary>
    /// <param name="room">A room found with <see cref="FindAsync"/>.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when everything is loaded.</returns>
    Task LoadForInvoiceAsync(Room room, CancellationToken cancellationToken);

    /// <summary>Find the owner's room that has a meter (ADR-31).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="meterId">The meter, in use or retired.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room as <see cref="FindAsync"/> gives it, or null if none of the owner's rooms has this meter.</returns>
    Task<Room?> FindByMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken);
}
