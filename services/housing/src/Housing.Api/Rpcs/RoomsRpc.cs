using Google.Protobuf.WellKnownTypes;
using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>Small tasks for areas, rooms, leases, residents and the room tab (tier 2, ADR-42).</summary>
/// <param name="rooms">The room service.</param>
public sealed class RoomsRpc(RoomService rooms) : Contracts.Rooms.RoomsBase
{
    public override async Task<Contracts.Area> AddArea(Contracts.AddAreaRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Area area = await rooms.AddAreaAsync(
            context.OwnerId(), request.Code, request.Name, request.Address, request.CollectionDay, request.DueDays, context.CancellationToken);
        return area.ToMessage();
    }

    public override async Task<Empty> ChangeAreaCode(Contracts.ChangeAreaCodeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.ChangeAreaCodeAsync(context.OwnerId(), request.Area, request.NewCode, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RenameArea(Contracts.RenameAreaRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.RenameAreaAsync(context.OwnerId(), request.Area, request.Name, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveArea(Contracts.RemoveAreaRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.RemoveAreaAsync(context.OwnerId(), request.Area, request.RemovedOn.Day("removed_on"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Room> AddRoom(Contracts.AddRoomRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        RoomKind kind = request.HasKind ? request.Kind.Same<RoomKind>("kind") : RoomKind.Room;
        Room room = await rooms.AddRoomAsync(context.OwnerId(), request.Area, request.Code, request.Name, kind, context.CancellationToken);
        return room.ToMessage();
    }

    public override async Task<Empty> ChangeRoomCode(Contracts.ChangeRoomCodeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.ChangeRoomCodeAsync(context.OwnerId(), request.Room, request.NewCode, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RenameRoom(Contracts.RenameRoomRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.RenameRoomAsync(context.OwnerId(), request.Room, request.Name, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> ChangeRoomKind(Contracts.ChangeRoomKindRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.ChangeRoomKindAsync(context.OwnerId(), request.Room, request.Kind.Same<RoomKind>("kind"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveRoom(Contracts.RemoveRoomRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.RemoveRoomAsync(context.OwnerId(), request.Room, request.RemovedOn.Day("removed_on"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> SetRoomPrice(Contracts.SetRoomPriceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.SetRoomPriceAsync(context.OwnerId(), request.Room, request.ChargeType, request.Price.Amount("price"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveRoomPrice(Contracts.RemoveRoomPriceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.RemoveRoomPriceAsync(context.OwnerId(), request.Room, request.ChargeType, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Document> SignLease(Contracts.SignLeaseRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Document lease = await rooms.SignLeaseAsync(
            context.OwnerId(), request.Room, request.TenantIds.Ids("tenant_ids"), request.Lease.Required("lease").ToLease(), context.CancellationToken);
        return lease.ToMessage();
    }

    public override async Task<Empty> EndLease(Contracts.EndLeaseRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.EndLeaseAsync(
            context.OwnerId(), request.LeaseId.Id("lease_id"), request.EndedOn.Day("ended_on"), request.Reason, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> MoveTenantIn(Contracts.MoveTenantInRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.MoveInAsync(context.OwnerId(), request.TenantId.Id("tenant_id"), request.Room, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> MoveTenantOut(Contracts.MoveTenantOutRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.MoveOutAsync(context.OwnerId(), request.TenantId.Id("tenant_id"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Charge> AddCharge(Contracts.AddChargeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Charge item = await rooms.AddChargeAsync(
            context.OwnerId(),
            request.Room,
            request.ChargeType,
            request.HasAmount ? request.Amount.Amount("amount") : null,
            request.AddedOn.Day("added_on"),
            request.HasNote ? request.Note : null,
            context.CancellationToken);
        return item.ToMessage();
    }

    public override async Task<Empty> CancelCharge(Contracts.CancelChargeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await rooms.CancelChargeAsync(context.OwnerId(), request.Room, request.ChargeId.Id("charge_id"), request.Reason, context.CancellationToken);
        return new Empty();
    }
}
