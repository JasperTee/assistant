namespace Housing.Application.Services;

/// <summary>Use cases for areas, rooms, leases, residents and the room tab (<see cref="RoomException"/>). Areas, rooms and charge types are reached by their codes (ADR-41).</summary>
/// <param name="areas">The owner's areas.</param>
/// <param name="rooms">The owner's rooms.</param>
/// <param name="people">Owners and tenants.</param>
/// <param name="documents">Documents, leases included.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves a command's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class RoomService(
    IAreaRepository areas,
    IRoomRepository rooms,
    IPersonRepository people,
    IDocumentRepository documents,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider time) : HousingService(auditLog, unitOfWork, time)
{
    /// <summary>
    /// Add an area for an owner; its code must be new among the owner's areas in use (ADR-41). It starts with the default charge types
    /// (ADR-27): RENT (per room), DEPOSIT, PAPERWORK and LATE (manual), none with a price; signing a lease sets a room's rent and
    /// deposit (ADR-40).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="code">The short code, such as "AT1".</param>
    /// <param name="name">The full name, such as "Riverside 1".</param>
    /// <param name="address">The street address.</param>
    /// <param name="collectionDay">The day of the month rent is collected, 1 to 28.</param>
    /// <param name="dueDays">Days after an invoice is issued before it is late.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new area.</returns>
    public async Task<Area> AddAreaAsync(
        Guid ownerId, string code, string name, string address, int collectionDay, int dueDays, CancellationToken cancellationToken)
    {
        _ = await people.FindOwnerAsync(ownerId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        await EnsureNewAreaCodeAsync(ownerId, code, cancellationToken);
        Area area = new Area(Guid.CreateVersion7(), ownerId, code, name, address, collectionDay, dueDays);
        areas.Add(area);
        await SaveAsync(ownerId, area.Id, cancellationToken);
        return area;
    }

    /// <summary>Change the code of one of the owner's areas, such as from "AT1" to "AT01"; it must be new among the owner's areas in use (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code now.</param>
    /// <param name="newCode">The new code.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangeAreaCodeAsync(Guid ownerId, string areaCode, string newCode, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        if (Codes.Check(newCode) != area.Code)
        {
            await EnsureNewAreaCodeAsync(ownerId, newCode, cancellationToken);
        }

        area.ChangeCode(newCode);
        await SaveAsync(ownerId, area.Id, cancellationToken);
    }

    /// <summary>Change the full name of one of the owner's areas.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RenameAreaAsync(Guid ownerId, string areaCode, string name, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        area.Rename(name);
        await SaveAsync(ownerId, area.Id, cancellationToken);
    }

    /// <summary>Take one of the owner's areas out of use once every room in it is removed; another area may take its code (ADR-39, ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="removedOn">The day it was taken out of use.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveAreaAsync(Guid ownerId, string areaCode, DateOnly removedOn, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        if (await rooms.AnyInUseAsync(area.Id, cancellationToken))
        {
            throw new RoomException(RoomException.AreaHasRoomsInUse);
        }

        area.Remove(removedOn);
        await SaveAsync(ownerId, area.Id, cancellationToken);
    }

    /// <summary>Add a room to one of the owner's areas; its code must be new among the area's rooms in use (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, such as "AT1".</param>
    /// <param name="code">The room's code, such as "P1"; the room is then "AT1_P1".</param>
    /// <param name="name">The room's full name, such as "Room 1, ground floor".</param>
    /// <param name="kind">What is let: a room, a kiosk, a house or an annex (ADR-60).</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new room.</returns>
    public async Task<Room> AddRoomAsync(Guid ownerId, string areaCode, string code, string name, RoomKind kind, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        await EnsureNewRoomCodeAsync(area, code, cancellationToken);
        Room room = area.AddRoom(code, name, kind);
        await SaveAsync(ownerId, room.Id, cancellationToken);
        return room;
    }

    /// <summary>Change the code of one of the owner's rooms, such as "AT1_P1" to "P01"; it must be new among the area's rooms in use (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code now, such as "AT1_P1".</param>
    /// <param name="newCode">The room's new code, without the area's, such as "P01".</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangeRoomCodeAsync(Guid ownerId, string roomCode, string newCode, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        if (Codes.Check(newCode) != room.Code)
        {
            Area area = await areas.GetAsync(ownerId, Codes.Split(roomCode).Area, cancellationToken);
            await EnsureNewRoomCodeAsync(area, newCode, cancellationToken);
        }

        room.ChangeCode(newCode);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Change the full name of one of the owner's rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RenameRoomAsync(Guid ownerId, string roomCode, string name, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        room.Rename(name);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Change what one of the owner's rooms is, such as from a room to a kiosk; the next invoice has the charges of the new kind (ADR-60).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="kind">The new kind.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangeRoomKindAsync(Guid ownerId, string roomCode, RoomKind kind, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        room.ChangeKind(kind);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>
    /// Take one of the owner's rooms out of use, such as when it is pulled down; nobody may live in it and no draft may wait
    /// (330). Its meters are deleted; its invoices, charges and leases are kept, and another room may take its code (ADR-37, ADR-41, ADR-54).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="removedOn">The day it was taken out of use.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveRoomAsync(Guid ownerId, string roomCode, DateOnly removedOn, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadResidentsAsync(room, cancellationToken);
        await rooms.LoadTabAsync(room, cancellationToken);
        room.Remove(removedOn);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Set one of the owner's rooms' own price for a per-room or manual charge type, such as its internet; its rent and deposit come only from its lease.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="typeCode">A per-room or manual charge type of the room's area, other than RENT and DEPOSIT, such as "NET".</param>
    /// <param name="price">The price for one period, or the manual charge's default amount.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the price is saved.</returns>
    public async Task SetRoomPriceAsync(Guid ownerId, string roomCode, string typeCode, decimal price, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        room.SetPrice(room.Area.TypeOf(typeCode).Id, price);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Remove one of the owner's rooms' own price for a charge type; the area's price applies again (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="typeCode">The charge type's code.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveRoomPriceAsync(Guid ownerId, string roomCode, string typeCode, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        room.RemovePrice(room.Area.TypeOf(typeCode).Id);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>
    /// Sign a lease for one of the owner's rooms with one or more of the owner's tenants (ADR-20). The room must have no lease in force (102),
    /// and the new lease cannot start before the room's last lease ended (104); both are checked against the database (ADR-32). The
    /// room's prices for the area's RENT and DEPOSIT types become the lease's (ADR-40, ADR-41).
    /// </summary>
    /// <param name="ownerId">The owner, who signs as party A.</param>
    /// <param name="roomCode">The room let, such as "AT1_P1".</param>
    /// <param name="tenantIds">The tenants renting it; each needs a phone number.</param>
    /// <param name="lease">The contract, copied from the paper.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The signed lease.</returns>
    public async Task<Lease> SignLeaseAsync(
        Guid ownerId, string roomCode, IReadOnlyList<Guid> tenantIds, Lease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantIds);
        ArgumentNullException.ThrowIfNull(lease);
        Person owner = await people.FindOwnerAsync(ownerId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        List<Tenant> tenants = new List<Tenant>();
        foreach (Guid tenantId in tenantIds.Distinct())
        {
            tenants.Add(await people.FindTenantAsync(ownerId, tenantId, cancellationToken)
                ?? throw new PersonException(PersonException.PersonNotFound));
        }

        await SignLeaseAsync((Owner)owner, room, tenants, lease, cancellationToken);
        await SaveAsync(ownerId, lease.Id, cancellationToken);
        return lease;
    }

    /// <summary>
    /// The step behind <see cref="SignLeaseAsync(Guid, string, IReadOnlyList{Guid}, Lease, CancellationToken)"/>: check the room's
    /// other leases in the database (102, 104), then sign (ADR-32); a workflow calls it too (ADR-42).
    /// </summary>
    /// <param name="owner">The owner, already found.</param>
    /// <param name="room">The room, already found.</param>
    /// <param name="tenants">The tenants, already found or just made.</param>
    /// <param name="lease">The contract, copied from the paper.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>A task that completes when the lease is signed.</returns>
    internal async Task SignLeaseAsync(Owner owner, Room room, IReadOnlyList<Tenant> tenants, Lease lease, CancellationToken cancellationToken)
    {
        Document? last = await documents.FindLastLeaseAsync(room.Id, cancellationToken);
        if (last is not null && ((Lease)last).IsActive)
        {
            throw new RoomException(RoomException.RoomAlreadyLet);
        }

        if (last is not null && lease.StartOn < ((Lease)last).EndedOn)
        {
            throw new RoomException(
                RoomException.LeaseStartsBeforeLastEnded, $"{room.Code}: a new lease cannot start before the last one ended on {((Lease)last).EndedOn}.");
        }

        owner.SignLease(room, tenants, lease);
    }

    /// <summary>End one of the owner's leases.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="leaseId">The lease.</param>
    /// <param name="endedOn">The real last day.</param>
    /// <param name="reason">Why it ended.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the lease is ended and saved.</returns>
    public async Task EndLeaseAsync(Guid ownerId, Guid leaseId, DateOnly endedOn, string reason, CancellationToken cancellationToken)
    {
        Document lease = await FindLeaseAsync(ownerId, leaseId, cancellationToken);
        ((Lease)lease).End(endedOn, reason);
        await SaveAsync(ownerId, lease.Id, cancellationToken);
    }

    /// <summary>Add one of the owner's tenants to a room that has a lease in force, such as someone who shares it (ADR-53).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the move is saved.</returns>
    public async Task MoveInAsync(Guid ownerId, Guid tenantId, string roomCode, CancellationToken cancellationToken)
    {
        Person tenant = await people.FindTenantAsync(ownerId, tenantId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await FindLeaseInForceAsync(room, cancellationToken);
        ((Tenant)tenant).MoveIn(room);
        await SaveAsync(ownerId, tenant.Id, cancellationToken);
    }

    /// <summary>
    /// Take one of the owner's tenants out of the room they live in, which has a lease in force (ADR-53). A tenant on that lease cannot
    /// leave while others still live there (129), and the last one leaves only a settled room (127) with no voided month to make again
    /// (331). Giving the room back is <c>TenancyWorkflow.MoveOutAsync</c>.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the move is saved.</returns>
    public async Task MoveOutAsync(Guid ownerId, Guid tenantId, CancellationToken cancellationToken)
    {
        Person tenant = await people.FindTenantAsync(ownerId, tenantId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Guid roomId = ((Tenant)tenant).RoomId ?? throw new RoomException(RoomException.ResidentNotFound);
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        Document lease = await FindLeaseInForceAsync(room, cancellationToken);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        if (room.Residents.Count > 1 && tenant.Documents.Any(document => document.Id == lease.Id))
        {
            throw new RoomException(
                RoomException.LeaseholderLeavesOthers, $"{tenant.LastName} {tenant.FirstName} is on the lease of {room.Code}, where {room.Residents.Count - 1} other(s) still live.");
        }

        if (room.Residents.Count == 1)
        {
            room.EnsureNoMonthToMakeAgain();
        }

        ((Tenant)tenant).MoveOut(room);
        await SaveAsync(ownerId, tenant.Id, cancellationToken);
    }

    private async Task<Lease> FindLeaseInForceAsync(Room room, CancellationToken cancellationToken)
    {
        Document? last = await documents.FindLastLeaseAsync(room.Id, cancellationToken);
        return last is Lease lease && lease.IsActive ? lease : throw new RoomException(RoomException.RoomHasNoLease);
    }

    /// <summary>Put one of the owner's charges on a room's tab: a deposit, the papers, a penalty, a repair, a credit. It goes on the room's next invoice.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="typeCode">The kind of money, one of the area's charge types, such as "LATE".</param>
    /// <param name="amount">The amount, negative for a credit; null to use the room's own amount for the type, else the type's price.</param>
    /// <param name="addedOn">The day it was added.</param>
    /// <param name="note">A note printed on the invoice, or null.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The charge on the tab.</returns>
    public async Task<Charge> AddChargeAsync(
        Guid ownerId, string roomCode, string typeCode, decimal? amount, DateOnly addedOn, string? note, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        Charge item = AddCharge(room, typeCode, amount, addedOn, note);
        await SaveAsync(ownerId, item.Id, cancellationToken);
        return item;
    }

    /// <summary>Cancel one of the owner's items that is on a room's tab or on a draft (ADR-21).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="itemId">The item, as the room's tab shows it.</param>
    /// <param name="reason">Why it is cancelled.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the cancel is saved.</returns>
    public async Task CancelChargeAsync(Guid ownerId, string roomCode, Guid itemId, string reason, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadTabAsync(room, cancellationToken);
        room.CancelCharge(itemId, reason);
        await SaveAsync(ownerId, itemId, cancellationToken);
    }

    /// <summary>The step behind <see cref="AddChargeAsync"/>, for a room already found; a workflow calls it too (ADR-42).</summary>
    /// <param name="room">The room.</param>
    /// <param name="typeCode">The kind of money, such as "LATE".</param>
    /// <param name="amount">The amount, or null for the room's own amount or the type's price.</param>
    /// <param name="addedOn">The day it was added.</param>
    /// <param name="note">A note printed on the invoice, or null.</param>
    /// <returns>The charge on the tab.</returns>
    internal static Charge AddCharge(Room room, string typeCode, decimal? amount, DateOnly addedOn, string? note) =>
        room.AddCharge(room.Area.TypeOf(typeCode).Id, amount, addedOn, note);

    private async Task EnsureNewAreaCodeAsync(Guid ownerId, string code, CancellationToken cancellationToken)
    {
        string value = Codes.Check(code);
        if (await areas.CodeInUseAsync(ownerId, value, cancellationToken))
        {
            throw new RoomException(RoomException.DuplicateAreaCode, $"The owner already has an area in use coded {value}.");
        }
    }

    private async Task EnsureNewRoomCodeAsync(Area area, string code, CancellationToken cancellationToken)
    {
        string value = Codes.Check(code);
        if (await rooms.CodeInUseAsync(area.Id, value, cancellationToken))
        {
            throw new RoomException(RoomException.DuplicateRoomCode, $"{area.Code} already has a room in use coded {value}.");
        }
    }

    private async Task<Lease> FindLeaseAsync(Guid ownerId, Guid leaseId, CancellationToken cancellationToken) =>
        await documents.FindAsync<Lease>(ownerId, leaseId, cancellationToken) ?? throw new RoomException(RoomException.LeaseNotFound);
}
