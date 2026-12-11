using Google.Protobuf.WellKnownTypes;
using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>The owner's questions; they change nothing (ADR-45).</summary>
/// <param name="queries">The query workflow.</param>
public sealed class QueriesRpc(QueryWorkflow queries) : Contracts.Queries.QueriesBase
{
    public override async Task<Contracts.AreaList> ListAreas(Empty request, ServerCallContext context)
    {
        IReadOnlyList<Area> areas = await queries.ListAreasAsync(context.OwnerId(), context.CancellationToken);
        Contracts.AreaList list = new Contracts.AreaList();
        list.Areas.Add(areas.Select(area => area.ToMessage()));
        return list;
    }

    public override async Task<Contracts.AreaOverview> GetArea(Contracts.GetAreaRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        AreaOverview overview = await queries.GetAreaAsync(context.OwnerId(), request.Area, context.CancellationToken);
        return overview.ToMessage();
    }

    public override async Task<Contracts.RoomOverview> GetRoom(Contracts.GetRoomRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        RoomOverview overview = await queries.GetRoomAsync(context.OwnerId(), request.Room, context.CancellationToken);
        return overview.ToMessage();
    }

    public override async Task<Contracts.Invoice> GetInvoice(Contracts.GetInvoiceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Invoice invoice = await queries.GetInvoiceAsync(context.OwnerId(), request.Number, context.CancellationToken);
        return invoice.ToMessage();
    }

    public override async Task<Contracts.Invoice> GetDraft(Contracts.GetDraftRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Invoice draft = await queries.GetDraftAsync(context.OwnerId(), request.Room, request.Year, request.Month, context.CancellationToken);
        return draft.ToMessage();
    }

    public override async Task<Contracts.RoomInvoiceList> ListUnpaid(Contracts.ListUnpaidRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyList<RoomInvoice> unpaid = await queries.ListUnpaidAsync(
            context.OwnerId(),
            request.HasArea ? request.Area : null,
            request.HasOverdueOn ? request.OverdueOn.Day("overdue_on") : null,
            context.CancellationToken);
        Contracts.RoomInvoiceList list = new Contracts.RoomInvoiceList();
        list.Invoices.Add(unpaid.Select(line => line.ToMessage()));
        return list;
    }

    public override async Task<Contracts.ExpiringPaperList> ListExpiring(Contracts.ListExpiringRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyList<ExpiringPaper> papers = await queries.ListExpiringAsync(
            context.OwnerId(), request.From.Day("from"), request.To.Day("to"), context.CancellationToken);
        Contracts.ExpiringPaperList list = new Contracts.ExpiringPaperList();
        list.Papers.Add(papers.Select(paper => paper.ToMessage()));
        return list;
    }

    public override async Task<Contracts.TenantList> ListTenants(Contracts.ListTenantsRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyList<TenantLine> tenants = await queries.ListTenantsAsync(context.OwnerId(), request.HasArea ? request.Area : null, context.CancellationToken);
        Contracts.TenantList list = new Contracts.TenantList();
        list.Tenants.Add(tenants.Select(line => line.ToMessage()));
        return list;
    }

    public override async Task<Contracts.Everything> GetEverything(Empty request, ServerCallContext context)
    {
        Everything everything = await queries.GetEverythingAsync(context.OwnerId(), context.CancellationToken);
        return everything.ToMessage();
    }
}
