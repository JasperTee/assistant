namespace Housing.Application.Workflows;

/// <summary>An area with its rooms in use and which of them are let (ADR-45).</summary>
/// <param name="Area">The area, with its charge types.</param>
/// <param name="Rooms">Its rooms in use, with their residents, ordered by code.</param>
/// <param name="LetRoomIds">The rooms that have a lease in force.</param>
public sealed record AreaOverview(Area Area, IReadOnlyList<Room> Rooms, IReadOnlySet<Guid> LetRoomIds);

/// <summary>A room with everything the owner asks about it (ADR-45).</summary>
/// <param name="Room">The room, with its area, meters, residents, tab and invoices, voided ones included; the API leaves those out.</param>
/// <param name="Lease">Its lease in force, or null.</param>
public sealed record RoomOverview(Room Room, Lease? Lease);

/// <summary>An invoice with the full code of its room (ADR-45).</summary>
/// <param name="RoomCode">The room, such as "AT1_P1".</param>
/// <param name="Invoice">The invoice, with its items and payments.</param>
public sealed record RoomInvoice(string RoomCode, Invoice Invoice);

/// <summary>A paper that runs out soon: a lease in force, a residence registration or an ID card (ADR-45).</summary>
/// <param name="Paper">The document.</param>
/// <param name="ExpiresOn">The day it runs out: a lease's contract end, a registration's or a card's expiry.</param>
/// <param name="Holders">The tenants who keep it.</param>
/// <param name="RoomCode">For a lease, the room it lets, such as "AT1_P1"; null for the others.</param>
public sealed record ExpiringPaper(Document Paper, DateOnly ExpiresOn, IReadOnlyList<Tenant> Holders, string? RoomCode);

/// <summary>A tenant and the room they live in (ADR-45).</summary>
/// <param name="Tenant">The tenant, with their documents.</param>
/// <param name="RoomCode">The room they live in, such as "AT1_P1"; null if they live nowhere.</param>
public sealed record TenantLine(Tenant Tenant, string? RoomCode);

/// <summary>All the service keeps for one owner, for the workbook: what is removed, ended, voided or cancelled included (ADR-59).</summary>
/// <param name="Owner">The owner, with their documents; every lease is one of them.</param>
/// <param name="Areas">The areas with their charge types, ordered by code.</param>
/// <param name="Rooms">The rooms with their meters, charges and invoices, ordered by full code.</param>
/// <param name="Tenants">The tenants with their documents, ordered by room code then name.</param>
/// <param name="History">The audit log, oldest first.</param>
public sealed record Everything(
    Owner Owner, IReadOnlyList<Area> Areas, IReadOnlyList<Room> Rooms, IReadOnlyList<TenantLine> Tenants, IReadOnlyList<AuditEntry> History);
