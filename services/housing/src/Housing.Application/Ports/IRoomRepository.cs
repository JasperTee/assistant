namespace Housing.Application.Ports;

/// <summary>
/// An owner's rooms. A room comes with its area (fees and meters) and its leases; the <c>Load…</c> methods add what one command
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

    /// <summary>Find one of the owner's rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room with its area and leases, or null if the owner has none with this id.</returns>
    Task<Room?> FindAsync(Guid ownerId, Guid roomId, CancellationToken cancellationToken);

    /// <summary>Load the room's tab: the owner's items on the tab or on a draft, and the drafts they are on.</summary>
    /// <param name="room">A room found with <see cref="FindAsync"/>.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the tab is loaded.</returns>
    Task LoadTabAsync(Room room, CancellationToken cancellationToken);

    /// <summary>
    /// Load what <see cref="Room.CreateInvoice"/> needs for a lease: the room's residents and tab, the lease's invoices with their
    /// items and payments, and the rooms sharing the room's meters with their residents.
    /// </summary>
    /// <param name="room">A room found with <see cref="FindAsync"/>.</param>
    /// <param name="lease">The lease the invoice is for.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when everything is loaded.</returns>
    Task LoadForInvoiceAsync(Room room, Lease lease, CancellationToken cancellationToken);

    /// <summary>Load the rooms of the area that have ever used a meter, so <see cref="Area.ReplaceMeter"/> can re-point them.</summary>
    /// <param name="area">An area found with <see cref="IAreaRepository"/>.</param>
    /// <param name="meterId">The meter.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the rooms are loaded.</returns>
    Task LoadUsingMeterAsync(Area area, Guid meterId, CancellationToken cancellationToken);
}
