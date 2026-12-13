using Google.Protobuf.WellKnownTypes;
using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>Small tasks for charge types, meters, invoices and payments (tier 2, ADR-42).</summary>
/// <param name="invoices">The invoice service.</param>
public sealed class InvoicesRpc(InvoiceService invoices) : Contracts.Invoices.InvoicesBase
{
    public override async Task<Contracts.ChargeType> AddChargeType(Contracts.AddChargeTypeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ChargeType type = await invoices.AddChargeTypeAsync(
            context.OwnerId(),
            request.Area,
            request.Code,
            request.Name,
            request.Method.Same<ChargeMethod>("method"),
            request.HasUnitPrice ? request.UnitPrice.Amount("unit_price") : null,
            request.HasUnit ? request.Unit : null,
            context.CancellationToken);
        return type.ToMessage();
    }

    public override async Task<Empty> ChangePrice(Contracts.ChangePriceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.ChangePriceAsync(
            context.OwnerId(), request.Area, request.ChargeType, request.HasUnitPrice ? request.UnitPrice.Amount("unit_price") : null, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> ChangeChargeTypeCode(Contracts.ChangeChargeTypeCodeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.ChangeChargeTypeCodeAsync(context.OwnerId(), request.Area, request.ChargeType, request.NewCode, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RenameChargeType(Contracts.RenameChargeTypeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RenameChargeTypeAsync(context.OwnerId(), request.Area, request.ChargeType, request.Name, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> LimitChargeType(Contracts.LimitChargeTypeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<RoomKind> kinds = request.RoomKinds.Select(kind => kind.Same<RoomKind>("room_kinds")).ToList();
        await invoices.LimitChargeTypeAsync(context.OwnerId(), request.Area, request.ChargeType, kinds, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveChargeType(Contracts.RemoveChargeTypeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RemoveChargeTypeAsync(context.OwnerId(), request.Area, request.ChargeType, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Meter> AddMeter(Contracts.AddMeterRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Meter meter = await invoices.AddMeterAsync(
            context.OwnerId(), request.Room, request.ChargeType, request.InstalledOn.Day("installed_on"), request.StartValue, context.CancellationToken);
        return meter.ToMessage(request.ChargeType.Trim().ToUpperInvariant());
    }

    public override async Task<Empty> RecordReading(Contracts.RecordReadingRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RecordReadingAsync(
            context.OwnerId(), request.Room, request.ChargeType, request.ReadOn.Day("read_on"), request.Value, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveLastReading(Contracts.RemoveLastReadingRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RemoveLastReadingAsync(context.OwnerId(), request.Room, request.ChargeType, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RemoveMeter(Contracts.RemoveMeterRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RemoveMeterAsync(context.OwnerId(), request.Room, request.ChargeType, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Meter> ReplaceMeter(Contracts.ReplaceMeterRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Meter meter = await invoices.ReplaceMeterAsync(
            context.OwnerId(),
            request.Room,
            request.ChargeType,
            request.ReplacedOn.Day("replaced_on"),
            request.OldFinalValue,
            request.NewStartValue,
            context.CancellationToken);
        return meter.ToMessage(request.ChargeType.Trim().ToUpperInvariant());
    }

    public override async Task<Empty> PutMeterBehind(Contracts.PutMeterBehindRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.PutMeterBehindAsync(
            context.OwnerId(), request.Room, request.ChargeType, request.HasMainRoom ? request.MainRoom : null, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Invoice> CreateInvoice(Contracts.CreateInvoiceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Invoice draft = await invoices.CreateInvoiceAsync(
            context.OwnerId(),
            request.Room,
            request.Year,
            request.Month,
            request.HasMovedInOn ? request.MovedInOn.Day("moved_in_on") : null,
            context.CancellationToken);
        return draft.ToMessage();
    }

    public override async Task<Empty> RemoveDraft(Contracts.RemoveDraftRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RemoveDraftAsync(context.OwnerId(), request.Room, request.Year, request.Month, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Invoice> IssueInvoice(Contracts.IssueInvoiceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Invoice invoice = await invoices.IssueInvoiceAsync(
            context.OwnerId(), request.Room, request.Year, request.Month, request.IssuedOn.Day("issued_on"), context.CancellationToken);
        return invoice.ToMessage();
    }

    public override async Task<Empty> VoidInvoice(Contracts.VoidInvoiceRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.VoidInvoiceAsync(context.OwnerId(), request.Number, request.Reason, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Contracts.Payment> Pay(Contracts.PayRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Payment payment = await invoices.PayAsync(
            context.OwnerId(), request.Number, request.Amount.Amount("amount"), request.PaidOn.Day("paid_on"), context.CancellationToken);
        return payment.ToMessage();
    }

    public override async Task<Empty> RemovePayment(Contracts.RemovePaymentRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RemovePaymentAsync(context.OwnerId(), request.Number, request.PaymentId.Id("payment_id"), context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> RecordImage(Contracts.RecordImageRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.RecordImageAsync(context.OwnerId(), request.Number, request.FileName, request.Path, context.CancellationToken);
        return new Empty();
    }

    public override async Task<Empty> WriteNote(Contracts.WriteNoteRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        await invoices.WriteNoteAsync(context.OwnerId(), request.Number, request.HasNote ? request.Note : null, context.CancellationToken);
        return new Empty();
    }
}
