namespace Housing.Application.Services;

/// <summary>Use cases for areas, rooms, leases, residents and the room tab (<see cref="RoomException"/>). One action per method; the app loops (ADR-18).</summary>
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
    // the charge types every new area starts with (ADR-27); names are the owner's words, printed on invoices
    private static readonly (string Name, ChargeMethod Method)[] DefaultChargeTypes =
    [
        ("Tiền phòng", ChargeMethod.PerRoom),
        ("Tiền cọc", ChargeMethod.Manual),
        ("Phí giấy tờ", ChargeMethod.Manual),
        ("Phạt trễ hạn", ChargeMethod.Manual),
    ];

    /// <summary>
    /// Add an area for an owner; its name must be new among the owner's areas. It starts with the default charge types: rent (per room,
    /// each room sets its price), deposit, papers and late penalty (manual, no price yet).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="name">The name, such as "An Tây 1".</param>
    /// <param name="address">The street address.</param>
    /// <param name="collectionDay">The day of the month rent is collected, 1 to 28.</param>
    /// <param name="dueDays">Days after an invoice is issued before it is late.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new area.</returns>
    public async Task<Area> AddAreaAsync(
        Guid ownerId, string name, string address, int collectionDay, int dueDays, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _ = await people.FindOwnerAsync(ownerId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        if (await areas.NameExistsAsync(ownerId, name.Trim(), cancellationToken))
        {
            throw new RoomException(RoomException.DuplicateAreaName);
        }

        Area area = new Area(Guid.CreateVersion7(), ownerId, name, address, collectionDay, dueDays);
        foreach ((string? typeName, ChargeMethod method) in DefaultChargeTypes)
        {
            area.AddChargeType(typeName, method, unitPrice: null);
        }

        areas.Add(area);
        await SaveAsync(ownerId, area.Id, cancellationToken);
        return area;
    }

    /// <summary>Add a room to one of the owner's areas; its name must be new in the area.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area.</param>
    /// <param name="name">The room's name, such as "Phòng 1".</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new room.</returns>
    public async Task<Room> AddRoomAsync(Guid ownerId, Guid areaId, string name, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Area area = await areas.FindAsync(ownerId, areaId, cancellationToken) ?? throw new RoomException(RoomException.AreaNotFound);
        if (await rooms.NameExistsAsync(areaId, name.Trim(), cancellationToken))
        {
            throw new RoomException(RoomException.DuplicateRoomName);
        }

        Room room = area.AddRoom(name);
        await SaveAsync(ownerId, room.Id, cancellationToken);
        return room;
    }

    /// <summary>Set one of the owner's rooms' own price for a per-room charge type, such as its rent; invoices made from now on use it.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="chargeTypeId">A per-room charge type of the room's area.</param>
    /// <param name="price">The price for one period.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the price is saved.</returns>
    public async Task SetRoomPriceAsync(Guid ownerId, Guid roomId, Guid chargeTypeId, decimal price, CancellationToken cancellationToken)
    {
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        room.SetPrice(chargeTypeId, price);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Sign a lease for one of the owner's rooms with one or more of the owner's tenants (ADR-20).</summary>
    /// <param name="ownerId">The owner, who signs as the landlord.</param>
    /// <param name="roomId">The room let.</param>
    /// <param name="tenantIds">The tenants renting it; each needs a phone number.</param>
    /// <param name="lease">The contract, copied from the paper.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The signed lease.</returns>
    public async Task<Lease> SignLeaseAsync(
        Guid ownerId, Guid roomId, IReadOnlyList<Guid> tenantIds, Lease lease, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantIds);
        ArgumentNullException.ThrowIfNull(lease);
        Person owner = await people.FindOwnerAsync(ownerId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        List<Tenant> tenants = new List<Tenant>();
        foreach (Guid tenantId in tenantIds.Distinct())
        {
            tenants.Add(await people.FindTenantAsync(ownerId, tenantId, cancellationToken)
                ?? throw new PersonException(PersonException.PersonNotFound));
        }

        ((Owner)owner).SignLease(room, tenants, lease);
        await SaveAsync(ownerId, lease.Id, cancellationToken);
        return lease;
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

    /// <summary>Record the deposit given back on one of the owner's ended leases.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="leaseId">The lease.</param>
    /// <param name="amount">What was given back.</param>
    /// <param name="returnedOn">The day it was given back.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the refund is recorded and saved.</returns>
    public async Task ReturnDepositAsync(Guid ownerId, Guid leaseId, decimal amount, DateOnly returnedOn, CancellationToken cancellationToken)
    {
        Document lease = await FindLeaseAsync(ownerId, leaseId, cancellationToken);
        ((Lease)lease).ReturnDeposit(amount, returnedOn);
        await SaveAsync(ownerId, lease.Id, cancellationToken);
    }

    /// <summary>Move one of the owner's tenants into one of the owner's rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the move is saved.</returns>
    public async Task MoveInAsync(Guid ownerId, Guid tenantId, Guid roomId, CancellationToken cancellationToken)
    {
        Person tenant = await people.FindTenantAsync(ownerId, tenantId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        ((Tenant)tenant).MoveIn(room);
        await SaveAsync(ownerId, tenant.Id, cancellationToken);
    }

    /// <summary>Move one of the owner's tenants out of the room they live in.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the move is saved.</returns>
    public async Task MoveOutAsync(Guid ownerId, Guid tenantId, CancellationToken cancellationToken)
    {
        Person tenant = await people.FindTenantAsync(ownerId, tenantId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Guid roomId = ((Tenant)tenant).RoomId ?? throw new RoomException(RoomException.ResidentNotFound);
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        ((Tenant)tenant).MoveOut(room);
        await SaveAsync(ownerId, tenant.Id, cancellationToken);
    }

    /// <summary>Put one of the owner's charges on a room's tab: a deposit, the papers, a penalty, a repair, a credit. It goes on the room's next invoice.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="chargeTypeId">The kind of money, one of the area's charge types.</param>
    /// <param name="amount">The amount, negative for a credit; null to use the type's price.</param>
    /// <param name="addedOn">The day it was added.</param>
    /// <param name="note">A note printed on the invoice, or null.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The charge on the tab.</returns>
    public async Task<Charge> AddChargeAsync(
        Guid ownerId, Guid roomId, Guid chargeTypeId, decimal? amount, DateOnly addedOn, string? note, CancellationToken cancellationToken)
    {
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        Charge item = room.AddCharge(chargeTypeId, amount, addedOn, note);
        await SaveAsync(ownerId, item.Id, cancellationToken);
        return item;
    }

    /// <summary>Cancel one of the owner's items that is on a room's tab or on a draft (ADR-21).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="reason">Why it is cancelled.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the cancel is saved.</returns>
    public async Task CancelChargeAsync(Guid ownerId, Guid roomId, Guid itemId, string reason, CancellationToken cancellationToken)
    {
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        await rooms.LoadTabAsync(room, cancellationToken);
        room.CancelCharge(itemId, reason);
        await SaveAsync(ownerId, itemId, cancellationToken);
    }

    private async Task<Lease> FindLeaseAsync(Guid ownerId, Guid leaseId, CancellationToken cancellationToken) =>
        await documents.FindAsync<Lease>(ownerId, leaseId, cancellationToken) ?? throw new RoomException(RoomException.LeaseNotFound);
}
