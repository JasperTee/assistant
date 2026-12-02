using System.Globalization;

namespace Housing.Application.Services;

/// <summary>Use cases for charge types, meters, invoices and payments (<see cref="InvoiceException"/>). One action per method: one invoice for one room (ADR-18).</summary>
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
    /// <summary>Add a kind of money to one of the owner's areas, such as electricity or internet; its name must be new in the area (ADR-27).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaId">The area.</param>
    /// <param name="name">The name printed on invoices, such as "Electricity".</param>
    /// <param name="method">Metered, per person, per room or manual.</param>
    /// <param name="unitPrice">The area's price, or a manual charge's default; null where the method allows none.</param>
    /// <param name="unit">The unit of a metered type, such as "kWh"; null for the others.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new charge type.</returns>
    public async Task<ChargeType> AddChargeTypeAsync(
        Guid ownerId, Guid areaId, string name, ChargeMethod method, decimal? unitPrice, string? unit, CancellationToken cancellationToken)
    {
        Area area = await areas.FindAsync(ownerId, areaId, cancellationToken) ?? throw new RoomException(RoomException.AreaNotFound);
        ChargeType type = area.AddChargeType(name, method, unitPrice, unit);
        await SaveAsync(ownerId, type.Id, cancellationToken);
        return type;
    }

    /// <summary>Change the area's price of one of the owner's charge types; invoices already made keep their price.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="chargeTypeId">The charge type.</param>
    /// <param name="unitPrice">The new price, or null where the method allows none.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangePriceAsync(Guid ownerId, Guid chargeTypeId, decimal? unitPrice, CancellationToken cancellationToken)
    {
        Area area = await areas.FindByChargeTypeAsync(ownerId, chargeTypeId, cancellationToken)
            ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound);
        area.ChargeTypes.Single(type => type.Id == chargeTypeId).ChangePrice(unitPrice);
        await SaveAsync(ownerId, chargeTypeId, cancellationToken);
    }

    /// <summary>
    /// Remove one of the owner's charge types, the defaults included, while no meter measures it and no charge of it waits on a tab
    /// or a draft; issued and cancelled charges keep its name (ADR-39).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="chargeTypeId">The charge type.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveChargeTypeAsync(Guid ownerId, Guid chargeTypeId, CancellationToken cancellationToken)
    {
        Area area = await areas.FindByChargeTypeAsync(ownerId, chargeTypeId, cancellationToken)
            ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound);
        if (await areas.ChargeTypeInUseAsync(chargeTypeId, cancellationToken))
        {
            throw new InvoiceException(InvoiceException.ChargeTypeInUse);
        }

        area.RemoveChargeType(chargeTypeId);
        await SaveAsync(ownerId, chargeTypeId, cancellationToken);
    }

    /// <summary>Install a meter in one of the owner's rooms for a metered charge type, such as electricity or water (ADR-31).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="chargeTypeId">The metered charge type it measures.</param>
    /// <param name="installedOn">The day it was installed; its first reading.</param>
    /// <param name="startValue">The number on the meter when installed.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new meter.</returns>
    public async Task<Meter> AddMeterAsync(
        Guid ownerId, Guid roomId, Guid chargeTypeId, DateOnly installedOn, int startValue, CancellationToken cancellationToken)
    {
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        Meter meter = room.AddMeter(chargeTypeId, installedOn, startValue);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
        return meter;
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
        Room room = await FindRoomOfMeterAsync(ownerId, meterId, cancellationToken);
        Meter meter = room.Meters.Single(meter => meter.Id == meterId);
        meter.Record(readOn, value);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
    }

    /// <summary>Remove the last reading of one of the owner's meters, such as one typed wrong, while it is not on an invoice (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="meterId">The meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveLastReadingAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken)
    {
        Room room = await FindRoomOfMeterAsync(ownerId, meterId, cancellationToken);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        room.RemoveLastReading(meterId);
        await SaveAsync(ownerId, meterId, cancellationToken);
    }

    /// <summary>Remove one of the owner's meters added by mistake, with its readings, while none of its usage is on an invoice (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="meterId">The meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken)
    {
        Room room = await FindRoomOfMeterAsync(ownerId, meterId, cancellationToken);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        room.RemoveMeter(meterId);
        await SaveAsync(ownerId, meterId, cancellationToken);
    }

    /// <summary>Replace one of the owner's meters: retire it with its final reading and install a new one in the same room.</summary>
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
        Room room = await FindRoomOfMeterAsync(ownerId, meterId, cancellationToken);
        Meter meter = room.ReplaceMeter(meterId, replacedOn, oldFinalValue, newStartValue);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
        return meter;
    }

    /// <summary>
    /// Make a draft invoice for one billing period of one of the owner's rooms (ADR-26): per-room and per-person charges for the period ahead,
    /// usage since the last issued reading, and everything waiting on the tab. On a move-in invoice, they run from the move-in day and
    /// usage starts from that day's reading. Made again for a period already issued, it bills only new usage and the tab (a final
    /// invoice). A new draft for the same period replaces the old one.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomId">The room.</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in, 1 to 12.</param>
    /// <param name="movedInOn">For a move-in invoice, the move-in day inside the period; null otherwise.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The draft.</returns>
    public async Task<Invoice> CreateInvoiceAsync(
        Guid ownerId, Guid roomId, int year, int month, DateOnly? movedInOn, CancellationToken cancellationToken)
    {
        Room room = await rooms.FindAsync(ownerId, roomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        Invoice invoice = room.CreateInvoice(year, month, movedInOn);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return invoice;
    }

    /// <summary>Remove one of the owner's drafts; the owner's charges on it go back to the room's tab (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The draft.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveDraftAsync(Guid ownerId, Guid invoiceId, CancellationToken cancellationToken)
    {
        Invoice invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        Room room = await rooms.FindAsync(ownerId, invoice.RoomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        await rooms.LoadTabAsync(room, cancellationToken);
        room.RemoveDraft(invoiceId);
        await SaveAsync(ownerId, invoiceId, cancellationToken);
    }

    /// <summary>Issue one of the owner's drafts with the next number of its month, such as "2026-12-003", counted per owner.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The draft.</param>
    /// <param name="issuedOn">The day it is issued.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The issued invoice.</returns>
    public async Task<Invoice> IssueInvoiceAsync(Guid ownerId, Guid invoiceId, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        Invoice invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        int numbered = await invoices.CountNumberedAsync(ownerId, invoice.Year, invoice.Month, cancellationToken);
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
        Invoice invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        invoice.Void(reason);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>
    /// Record a payment on one of the owner's issued invoices: from the tenant (positive), or back to the tenant when the invoice is
    /// negative, such as a final invoice that gives the deposit back (negative). Never past the balance (ADR-30).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="amount">The amount: positive from the tenant, negative back to the tenant.</param>
    /// <param name="paidOn">The day it was paid.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The payment.</returns>
    public async Task<Payment> PayAsync(Guid ownerId, Guid invoiceId, decimal amount, DateOnly paidOn, CancellationToken cancellationToken)
    {
        Invoice invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        Payment payment = invoice.Pay(amount, paidOn);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return payment;
    }

    /// <summary>Remove a payment recorded by mistake on one of the owner's invoices (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="paymentId">The payment.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemovePaymentAsync(Guid ownerId, Guid invoiceId, Guid paymentId, CancellationToken cancellationToken)
    {
        Invoice invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        invoice.RemovePayment(paymentId);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>Write the owner's note on one of their invoices, at any time; it replaces the earlier note (ADR-30).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="note">The note, or null or blank to remove it.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the note is saved.</returns>
    public async Task WriteNoteAsync(Guid ownerId, Guid invoiceId, string? note, CancellationToken cancellationToken)
    {
        Invoice invoice = await FindInvoiceAsync(ownerId, invoiceId, cancellationToken);
        invoice.WriteNote(note);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    private async Task<Room> FindRoomOfMeterAsync(Guid ownerId, Guid meterId, CancellationToken cancellationToken) =>
        await rooms.FindByMeterAsync(ownerId, meterId, cancellationToken)
            ?? throw new InvoiceException(InvoiceException.MeterNotFound, meterIds: [meterId]);

    private async Task<Invoice> FindInvoiceAsync(Guid ownerId, Guid invoiceId, CancellationToken cancellationToken) =>
        await invoices.FindAsync(ownerId, invoiceId, cancellationToken) ?? throw new InvoiceException(InvoiceException.InvoiceNotFound);
}
