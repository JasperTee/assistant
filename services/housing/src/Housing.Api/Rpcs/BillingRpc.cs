using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>Billing a whole area for a period (tier 1, ADR-42).</summary>
/// <param name="billing">The billing workflow.</param>
public sealed class BillingRpc(BillingWorkflow billing) : Contracts.Billing.BillingBase
{
    public override async Task<Contracts.AreaBill> BillArea(Contracts.BillAreaRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        AreaBill bill = await billing.BillAreaAsync(
            context.OwnerId(), request.Area, request.Year, request.Month, request.ReadOn.Day("read_on"), request.Rooms.ToLines(), context.CancellationToken);
        return bill.ToMessage();
    }

    public override async Task<Contracts.IssueAreaResponse> IssueArea(Contracts.IssueAreaRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        IReadOnlyList<RoomInvoice> issued = await billing.IssueAreaAsync(
            context.OwnerId(), request.Area, request.Year, request.Month, request.IssuedOn.Day("issued_on"), context.CancellationToken);
        Contracts.IssueAreaResponse response = new Contracts.IssueAreaResponse();
        response.Issued.Add(issued.Select(line => line.ToMessage()));
        return response;
    }
}
