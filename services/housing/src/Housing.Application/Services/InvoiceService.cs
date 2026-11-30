using System.Globalization;

namespace Housing.Application.Services;

/// <summary>Use cases for fees, meters, invoices and payments (<see cref="InvoiceException"/>). One action per method: one invoice for one room (ADR-18).</summary>
/// <param name="areas">The owner's areas.</param>
/// <param name="rooms">The owner's rooms.</param>
/// <param name="invoices">The owner's invoices.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves a command's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class InvoiceService(
    IAreaRepository areas,
    IRoomRepository rooms,
    IInvoiceRepository invoices,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider time) : HousingService(auditLog, unitOfWork, time)
{
    /// <summary>Add a fee to one of the owner's areas; its name must be new in the area.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area.</param>
    /// <param name="name">The name printed on invoices, such as "Điện".</param>
    /// <param name="method">Metered, per person or per room.</param>
    /// <param name="unitPrice">The price per unit, per person or per room.</param>
    /// <param name="unit">The unit of a metered fee, such as "kWh"; null for the others.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new fee.</returns>
    public async Task<Fee> AddFeeAsync(
        Guid ownerId, Guid areaId, string name, FeeMethod method, decimal unitPrice, string? unit, CancellationToken cancellationToken)
    {
        var area = await areas.FindAsync(ownerId, areaId, cancellationToken) ?? throw new RoomException(RoomException.AreaNotFound);
        var fee = area.AddFee(name, method, unitPrice, unit);
        await SaveAsync(ownerId, fee.Id, cancellationToken);
        return fee;
    }

    /// <summary>Change the price of one of the owner's fees; invoices already made keep their price.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="feeId">The fee.</param>
    /// <param name="unitPrice">The new price.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangeFeePriceAsync(Guid ownerId, Guid feeId, decimal unitPrice, CancellationToken cancellationToken)
    {
        var area = await areas.FindByFeeAsync(ownerId, feeId, cancellationToken) ?? throw new InvoiceException(InvoiceException.FeeNotFound);
        area.Fees.Single(fee => fee.Id == feeId).ChangePrice(unitPrice);
        await SaveAsync(ownerId, feeId, cancellationToken);
    }

    /// <summary>Exempt one of the owner's rooms from a fee of its area, fully (100) or partly; 0 removes the exemption.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="feeId">The fee.</param>
    /// <param name="percent">0 to 100.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the exemption is saved.</returns>
    public async Task ExemptAsync(Guid ownerId, Guid roomId, Guid feeId, decimal percent, CancellationToken cancellationToken)
    {
        var room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        room.Exempt(feeId, percent);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Install a meter for a metered fee of one of the owner's areas.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area.</param>
    /// <param name="feeId">The metered fee it measures.</param>
    /// <param name="installedOn">The day it was installed; its first reading.</param>
    /// <param name="startValue">The number on the meter when installed.</param>
    /// <param name="splitMode">How usage is split if several rooms share it.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new meter.</returns>
    public async Task<Meter> AddMeterAsync(
        Guid ownerId, Guid areaId, Guid feeId, DateOnly installedOn, int startValue, SplitMode splitMode, CancellationToken cancellationToken)
    {
        var area = await areas.FindAsync(ownerId, areaId, cancellationToken) ?? throw new RoomException(RoomException.AreaNotFound);
        var meter = area.AddMeter(feeId, installedOn, startValue, splitMode);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
        return meter;
    }

    /// <summary>Point one of the owner's rooms to a meter of its area; a shared meter is attached to each of its rooms.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="meterId">The meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task AttachMeterAsync(Guid ownerId, Guid roomId, Guid meterId, CancellationToken cancellationToken)
    {
        var room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        var meter = await FindMeterAsync(ownerId, meterId, cancellationToken);
        room.AttachMeter(meter);
        await SaveAsync(ownerId, room.Id, cancellationToken);
    }

    /// <summary>Record a reading of one of the owner's meters.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="meterId">The meter.</param>
    /// <param name="readOn">The day it was read.</param>
    /// <param name="value">The number on the meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the reading is saved.</returns>
    public async Task RecordReadingAsync(Guid ownerId, Guid meterId, DateOnly readOn, int value, CancellationToken cancellationToken)
    {
        var meter = await FindMeterAsync(ownerId, meterId, cancellationToken);
        meter.Record(readOn, value);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
    }

    /// <summary>Replace one of the owner's meters: retire it with its final reading, install a new one, re-point its rooms (ADR-13).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="meterId">The meter taken out.</param>
    /// <param name="replacedOn">The day of the swap.</param>
    /// <param name="oldFinalValue">The last number on the old meter.</param>
    /// <param name="newStartValue">The first number on the new meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new meter.</returns>
    public async Task<Meter> ReplaceMeterAsync(
        Guid ownerId, Guid meterId, DateOnly replacedOn, int oldFinalValue, int newStartValue, CancellationToken cancellationToken)
    {
        var area = await areas.FindByMeterAsync(ownerId, meterId, cancellationToken)
            ?? throw new InvoiceException(InvoiceException.MeterNotFound, meterIds: [meterId]);
        await rooms.LoadUsingMeterAsync(area, meterId, cancellationToken);
        var meter = area.ReplaceMeter(meterId, replacedOn, oldFinalValue, newStartValue);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
        return meter;
    }

    /// <summary>
    /// Make a draft invoice for one of the owner's rooms and a month, for the room's newest lease: the one in force, or the one just
    /// ended for the final invoice. A new draft for the same month replaces the old one.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="year">The invoice year.</param>
    /// <param name="month">The invoice month, 1 to 12.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The draft.</returns>
    public async Task<Invoice> CreateInvoiceAsync(Guid ownerId, Guid roomId, int year, int month, CancellationToken cancellationToken)
    {
        var room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        var lease = room.Leases.MaxBy(item => item.MovedInOn) ?? throw new RoomException(RoomException.RoomNeverLet);
        await rooms.LoadForInvoiceAsync(room, lease, cancellationToken);
        var invoice = room.CreateInvoice(lease, year, month);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return invoice;
    }

    /// <summary>Issue one of the owner's drafts with the next number of its month, such as "2026-12-003", counted per owner.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The draft.</param>
    /// <param name="issuedOn">The day it is issued.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The issued invoice.</returns>
    public async Task<Invoice> IssueInvoiceAsync(Guid ownerId, Guid invoiceId, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        var invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        var numbered = await invoices.CountNumberedAsync(ownerId, invoice.Year, invoice.Month, cancellationToken);
        invoice.Issue(string.Create(CultureInfo.InvariantCulture, $"{invoice.Year}-{invoice.Month:00}-{numbered + 1:000}"), issuedOn);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return invoice;
    }

    /// <summary>Void one of the owner's issued invoices that has no payments; every item on it is cancelled (ADR-21).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="reason">Why it is voided.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the void is saved.</returns>
    public async Task VoidInvoiceAsync(Guid ownerId, Guid invoiceId, string reason, CancellationToken cancellationToken)
    {
        var invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        invoice.Void(reason);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>Record a payment on one of the owner's issued invoices, never more than its balance.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="amount">The amount paid.</param>
    /// <param name="paidOn">The day it was paid.</param>
    /// <param name="fromDeposit">Whether it was taken from the deposit.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The payment.</returns>
    public async Task<Payment> PayAsync(
        Guid ownerId, Guid invoiceId, decimal amount, DateOnly paidOn, bool fromDeposit, CancellationToken cancellationToken)
    {
        var invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        var payment = invoice.Pay(amount, paidOn, fromDeposit);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return payment;
    }

    private async Task<Meter> FindMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken)
    {
        var area = await areas.FindByMeterAsync(ownerId, meterId, cancellationToken)
            ?? throw new InvoiceException(InvoiceException.MeterNotFound, meterIds: [meterId]);
        return area.Meters.Single(meter => meter.Id == meterId);
    }

    private async Task<Invoice> FindInvoiceAsync(Guid ownerId, Guid invoiceId, CancellationToken cancellationToken) =>
        await invoices.FindAsync(ownerId, invoiceId, cancellationToken) ?? throw new InvoiceException(InvoiceException.InvoiceNotFound);
}
