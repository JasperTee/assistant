namespace Housing.Application.Ports;

/// <summary>
/// Reads an owner's data for the app's questions, changing nothing (ADR-45). What it returns is not tracked, so it is never saved;
/// commands go through the other ports.
/// </summary>
public interface IHousingReader
{
    /// <summary>The owner's areas in use, with their charge types, ordered by code.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The areas.</returns>
    Task<IReadOnlyList<Area>> ListAreasAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>One of the owner's areas in use, with its charge types and its rooms in use (with their residents).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, in capitals.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area, or null if the owner has no area in use with this code.</returns>
    Task<Area?> FindAreaAsync(Guid ownerId, string areaCode, CancellationToken cancellationToken);

    /// <summary>The ids of the area's rooms that have a lease in force.</summary>
    /// <param name="areaId">The area, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room ids.</returns>
    Task<IReadOnlyList<Guid>> FindLetRoomIdsAsync(Guid areaId, CancellationToken cancellationToken);

    /// <summary>One of the owner's rooms in use, with its area, meters, residents, tab and invoices that are not voided.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, in capitals.</param>
    /// <param name="roomCode">The room's code, in capitals.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room, or null if the owner has no room in use with these codes.</returns>
    Task<Room?> FindRoomAsync(Guid ownerId, string areaCode, string roomCode, CancellationToken cancellationToken);

    /// <summary>The room's lease in force.</summary>
    /// <param name="roomId">The room, already found for the owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The lease, or null if the room is not let.</returns>
    Task<Lease?> FindLeaseInForceAsync(Guid roomId, CancellationToken cancellationToken);

    /// <summary>One of the owner's issued or voided invoices by its number, with its items and payments.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The number, such as "2026-11-001".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoice, or null if the owner has none with this number.</returns>
    Task<Invoice?> FindInvoiceAsync(Guid ownerId, string number, CancellationToken cancellationToken);

    /// <summary>The owner's issued invoices, with their items and payments, optionally of one area.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area, or null for every area.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoices.</returns>
    Task<IReadOnlyList<Invoice>> ListIssuedAsync(Guid ownerId, Guid? areaId, CancellationToken cancellationToken);

    /// <summary>The owner's tenants with their documents (leases included) and the documents' files.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The tenants.</returns>
    Task<IReadOnlyList<Tenant>> ListTenantsAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The full code of each of the owner's rooms, removed ones included, such as "AT1_P1", by room id.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The codes by room id.</returns>
    Task<IReadOnlyDictionary<Guid, string>> RoomCodesAsync(Guid ownerId, CancellationToken cancellationToken);
}
