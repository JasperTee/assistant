namespace Housing.Application.Ports;

/// <summary>
/// An owner's rooms. A room comes with its area (charge types) and its meters (with their readings); the <c>Load…</c> methods add what one command
/// needs on top, so a command never loads more than it uses (ADR-23).
/// </summary>
public interface IRoomRepository
{
    /// <summary>Whether one of the area's rooms in use already has this code (ADR-41).</summary>
    /// <param name="areaId">The area.</param>
    /// <param name="code">The code, in capitals.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if the code is taken.</returns>
    Task<bool> CodeInUseAsync(Guid areaId, string code, CancellationToken cancellationToken);

    /// <summary>Whether the area has a room that is not removed (ADR-39).</summary>
    /// <param name="areaId">The area, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>True if a room is still in use.</returns>
    Task<bool> AnyInUseAsync(Guid areaId, CancellationToken cancellationToken);

    /// <summary>Find one of the owner's rooms in use by its area's code and its own, as in "AT1_P1" (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, in capitals, such as "AT1".</param>
    /// <param name="roomCode">The room's code, in capitals, such as "P1".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room with its area and meters, or null if the owner has no room in use with these codes.</returns>
    Task<Room?> FindAsync(Guid ownerId, string areaCode, string roomCode, CancellationToken cancellationToken);

    /// <summary>Find one of the owner's rooms by its id, such as the room a tenant lives in.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room with its area and meters, or null if the owner has none with this id.</returns>
    Task<Room?> FindAsync(Guid ownerId, Guid roomId, CancellationToken cancellationToken);

    /// <summary>The area's rooms in use that have a lease in force, as an area is billed (ADR-42), ordered by code.</summary>
    /// <param name="areaId">The area, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rooms with their area and meters.</returns>
    Task<IReadOnlyList<Room>> FindLetAsync(Guid areaId, CancellationToken cancellationToken);

    /// <summary>The area's rooms in use, with their residents, ordered by code (ADR-45).</summary>
    /// <param name="areaId">The area, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rooms with their area and meters.</returns>
    Task<IReadOnlyList<Room>> ListAsync(Guid areaId, CancellationToken cancellationToken);

    /// <summary>All the owner's rooms, removed ones included, with everything on them: meters, charges and invoices of any status (ADR-59).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rooms with their area, ordered by full code.</returns>
    Task<IReadOnlyList<Room>> ListAllAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The full codes of some of the owner's rooms, removed ones included, such as "AT1_P1", by room id (ADR-45).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomIds">The rooms an answer names; another owner's are left out.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The codes by room id.</returns>
    Task<IReadOnlyDictionary<Guid, string>> CodesAsync(Guid ownerId, IReadOnlyCollection<Guid> roomIds, CancellationToken cancellationToken);

    /// <summary>Load the people living in the room.</summary>
    /// <param name="room">A room found by this repository.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the residents are loaded.</returns>
    Task LoadResidentsAsync(Room room, CancellationToken cancellationToken);

    /// <summary>Load the room's tab: the owner's items on the tab or on a draft, and the drafts they are on.</summary>
    /// <param name="room">A room found by this repository.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the tab is loaded.</returns>
    Task LoadTabAsync(Room room, CancellationToken cancellationToken);

    /// <summary>
    /// Load what <see cref="Room.CreateInvoice"/> needs: the room's residents and tab, and its invoices, voided ones included (with
    /// their items and payments); the meters behind this room's, and the invoices of the rooms its own meters are behind (ADR-61).
    /// </summary>
    /// <param name="room">A room found by this repository.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when everything is loaded.</returns>
    Task LoadForInvoiceAsync(Room room, CancellationToken cancellationToken);

    /// <summary>The owner's rooms removed before a day with no lease in force or ended after it; with their invoices (items, payments) and every charge of their tab.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rooms.</returns>
    Task<IReadOnlyList<Room>> FindRemovedBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>The owner's charges added before a day and cancelled while on a room's tab, never on an invoice.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="day">The cut-off day.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The charges.</returns>
    Task<IReadOnlyList<Charge>> FindCancelledChargesBeforeAsync(Guid ownerId, DateOnly day, CancellationToken cancellationToken);

    /// <summary>Every meter of the owner's rooms in use, with its readings.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The meters.</returns>
    Task<IReadOnlyList<Meter>> ListMetersAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>Delete a removed room with its invoices and every charge of its tab.</summary>
    /// <param name="room">A room found with <see cref="FindRemovedBeforeAsync"/>.</param>
    void Remove(Room room);

    /// <summary>Delete a charge.</summary>
    /// <param name="charge">The charge.</param>
    void Remove(Charge charge);

    /// <summary>Delete a retired meter with its readings.</summary>
    /// <param name="meter">The meter.</param>
    void Remove(Meter meter);
}
