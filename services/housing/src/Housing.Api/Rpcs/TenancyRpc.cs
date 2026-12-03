using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>Taking tenants in and seeing them out (tier 1, ADR-44).</summary>
/// <param name="tenancy">The tenancy workflow.</param>
public sealed class TenancyRpc(TenancyWorkflow tenancy) : Contracts.Tenancy.TenancyBase
{
    public override async Task<Contracts.TakenIn> TakeInTenant(Contracts.TakeInTenantRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        TakenIn takenIn = await tenancy.TakeInTenantAsync(
            context.OwnerId(),
            request.Room,
            request.MovedInOn.Day("moved_in_on"),
            request.TenantIds.Ids("tenant_ids"),
            request.Newcomers.ToNewcomers(),
            request.Lease.Required("lease").ToLease(),
            request.Lines.ToLines(),
            context.CancellationToken);
        return takenIn.ToMessage();
    }

    public override async Task<Contracts.Invoice> PrepareMoveOut(Contracts.PrepareMoveOutRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Invoice draft = await tenancy.PrepareMoveOutAsync(
            context.OwnerId(), request.Room, request.LastDay.Day("last_day"), request.Lines.ToLines(), context.CancellationToken);
        return draft.ToMessage();
    }

    public override async Task<Contracts.Invoice> MoveOut(Contracts.MoveOutRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Invoice final = await tenancy.MoveOutAsync(
            context.OwnerId(), request.Room, request.LastDay.Day("last_day"), request.Reason, request.HasNote ? request.Note : null, context.CancellationToken);
        return final.ToMessage();
    }
}
