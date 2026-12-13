using System.Globalization;

namespace Housing.Application.Services;

/// <summary>Use cases for charge types, meters, invoices and payments (<see cref="InvoiceException"/>). Charge types, meters and drafts are reached by codes, issued invoices by number (ADR-41).</summary>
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
    /// <summary>Add a kind of money to one of the owner's areas, such as electricity or internet; its code must be new in the area (ADR-27, ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, such as "AT1".</param>
    /// <param name="code">The type's short code, such as "ELEC".</param>
    /// <param name="name">The name printed on invoices, such as "Electricity".</param>
    /// <param name="method">Metered, per person, per room or manual.</param>
    /// <param name="unitPrice">The area's price, or a manual charge's default; null where the method allows none.</param>
    /// <param name="unit">The unit of a metered type, such as "kWh"; null for the others.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new charge type.</returns>
    public async Task<ChargeType> AddChargeTypeAsync(
        Guid ownerId,
        string areaCode,
        string code,
        string name,
        ChargeMethod method,
        decimal? unitPrice,
        string? unit,
        CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        ChargeType type = area.AddChargeType(code, name, method, unitPrice, unit);
        await SaveAsync(ownerId, type.Id, cancellationToken);
        return type;
    }

    /// <summary>Change the area's price of one of its charge types; invoices already made keep their price.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="typeCode">The charge type's code, such as "ELEC".</param>
    /// <param name="unitPrice">The new price, or null where the method allows none.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangePriceAsync(Guid ownerId, string areaCode, string typeCode, decimal? unitPrice, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        ChargeType type = area.TypeOf(typeCode);
        type.ChangePrice(unitPrice);
        await SaveAsync(ownerId, type.Id, cancellationToken);
    }

    /// <summary>Change the code of one of an area's charge types, such as from "ELEC" to "POWER"; RENT and DEPOSIT keep theirs (ADR-41).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="typeCode">The charge type's code now.</param>
    /// <param name="newCode">The new code, new in the area.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task ChangeChargeTypeCodeAsync(Guid ownerId, string areaCode, string typeCode, string newCode, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        ChargeType type = area.TypeOf(typeCode);
        area.ChangeTypeCode(type.Id, newCode);
        await SaveAsync(ownerId, type.Id, cancellationToken);
    }

    /// <summary>Change the name one of an area's charge types prints on invoices from now on; charges already made keep theirs.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="typeCode">The charge type's code.</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RenameChargeTypeAsync(Guid ownerId, string areaCode, string typeCode, string name, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        ChargeType type = area.TypeOf(typeCode);
        type.Rename(name);
        await SaveAsync(ownerId, type.Id, cancellationToken);
    }

    /// <summary>Let only some kinds of room pay one of an area's per-room or per-person charge types, any but RENT (ADR-60).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="typeCode">The charge type's code, such as "WATER".</param>
    /// <param name="kinds">The kinds that pay it; none for every kind.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task LimitChargeTypeAsync(
        Guid ownerId, string areaCode, string typeCode, IReadOnlyCollection<RoomKind> kinds, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        ChargeType type = area.TypeOf(typeCode);
        area.LimitChargeType(type.Id, kinds);
        await SaveAsync(ownerId, type.Id, cancellationToken);
    }

    /// <summary>
    /// Remove one of an area's charge types, any but RENT and DEPOSIT, while no meter measures it and no charge of it waits on a tab or
    /// a draft; issued and cancelled charges keep its name (ADR-39, ADR-41).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code.</param>
    /// <param name="typeCode">The charge type's code.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveChargeTypeAsync(Guid ownerId, string areaCode, string typeCode, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        ChargeType type = area.TypeOf(typeCode);
        if (await areas.ChargeTypeInUseAsync(type.Id, cancellationToken))
        {
            throw new InvoiceException(InvoiceException.ChargeTypeInUse);
        }

        area.RemoveChargeType(type.Id);
        await SaveAsync(ownerId, type.Id, cancellationToken);
    }

    /// <summary>Install a meter in one of the owner's rooms for a metered charge type, such as electricity or water (ADR-31).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="typeCode">The metered charge type it measures, such as "ELEC".</param>
    /// <param name="installedOn">The day it was installed; its first reading.</param>
    /// <param name="startValue">The number on the meter when installed.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new meter.</returns>
    public async Task<Meter> AddMeterAsync(
        Guid ownerId, string roomCode, string typeCode, DateOnly installedOn, int startValue, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        Meter meter = room.AddMeter(room.Area.TypeOf(typeCode).Id, installedOn, startValue);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
        return meter;
    }

    /// <summary>Record a reading of the meter in use of a room for a charge type, such as the electricity of "AT1_P1" (ADR-41); refused while the room has a draft (330).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code.</param>
    /// <param name="typeCode">The metered charge type, such as "ELEC".</param>
    /// <param name="readOn">The day it was read.</param>
    /// <param name="value">The number on the meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the reading is saved.</returns>
    public async Task RecordReadingAsync(Guid ownerId, string roomCode, string typeCode, DateOnly readOn, int value, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadTabAsync(room, cancellationToken);
        Meter meter = RecordReading(room, typeCode, readOn, value);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
    }

    /// <summary>Remove the last reading of a room's meter for a charge type, such as one typed wrong, while it is not on an invoice (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code.</param>
    /// <param name="typeCode">The metered charge type.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveLastReadingAsync(Guid ownerId, string roomCode, string typeCode, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        Meter meter = room.MeterOf(room.Area.TypeOf(typeCode));
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        room.RemoveLastReading(meter.Id);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
    }

    /// <summary>Remove a room's meter for a charge type added by mistake, with its readings, while none of its usage is on an invoice (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code.</param>
    /// <param name="typeCode">The metered charge type.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveMeterAsync(Guid ownerId, string roomCode, string typeCode, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        Meter meter = room.MeterOf(room.Area.TypeOf(typeCode));
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        room.RemoveMeter(meter.Id);
        await SaveAsync(ownerId, meter.Id, cancellationToken);
    }

    /// <summary>
    /// Say that a room's meter is behind another room's, such as an annex fed from the house: the other room's bill takes its usage off
    /// (ADR-61). Both rooms are in the same area and have a meter in use for the charge type.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The full code of the room whose meter is behind, such as "AT2_N2".</param>
    /// <param name="typeCode">The metered charge type.</param>
    /// <param name="mainRoomCode">The full code of the room whose meter counts both, such as "AT2_N1"; null when it is behind none any more.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task PutMeterBehindAsync(Guid ownerId, string roomCode, string typeCode, string? mainRoomCode, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        Meter meter = room.MeterOf(room.Area.TypeOf(typeCode));
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        room.PutMeterBehind(meter.Id, mainRoomCode is null ? null : await rooms.GetAsync(ownerId, mainRoomCode, cancellationToken));
        await SaveAsync(ownerId, meter.Id, cancellationToken);
    }

    /// <summary>Replace a room's meter for a charge type: retire it with its final reading and install a new one.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code.</param>
    /// <param name="typeCode">The metered charge type.</param>
    /// <param name="replacedOn">The day of the swap.</param>
    /// <param name="oldFinalValue">The last number on the old meter.</param>
    /// <param name="newStartValue">The first number on the new meter.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The new meter.</returns>
    public async Task<Meter> ReplaceMeterAsync(
        Guid ownerId,
        string roomCode,
        string typeCode,
        DateOnly replacedOn,
        int oldFinalValue,
        int newStartValue,
        CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        Meter oldMeter = room.MeterOf(room.Area.TypeOf(typeCode));
        Meter meter = room.ReplaceMeter(oldMeter.Id, replacedOn, oldFinalValue, newStartValue);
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
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in, 1 to 12.</param>
    /// <param name="movedInOn">For a move-in invoice, the move-in day inside the period; null otherwise, or to keep the day of the move-in draft it replaces (ADR-55).</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The draft.</returns>
    public async Task<Invoice> CreateInvoiceAsync(
        Guid ownerId, string roomCode, int year, int month, DateOnly? movedInOn, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        Invoice invoice = room.CreateInvoice(year, month, movedInOn);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return invoice;
    }

    /// <summary>Remove a room's draft for a period; the owner's charges on it go back to the room's tab (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code.</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemoveDraftAsync(Guid ownerId, string roomCode, int year, int month, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadTabAsync(room, cancellationToken);
        Invoice draft = room.DraftOf(year, month);
        room.RemoveDraft(draft.Id);
        await SaveAsync(ownerId, draft.Id, cancellationToken);
    }

    /// <summary>Issue a room's draft for a period with the next number of its month, such as "2026-12-003", counted per owner.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code.</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in.</param>
    /// <param name="issuedOn">The day it is issued.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The issued invoice.</returns>
    public async Task<Invoice> IssueInvoiceAsync(
        Guid ownerId, string roomCode, int year, int month, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadTabAsync(room, cancellationToken);
        Invoice invoice = room.DraftOf(year, month);
        int numbered = await invoices.CountNumberedAsync(ownerId, invoice.Year, invoice.Month, cancellationToken);
        Issue(invoice, numbered + 1, issuedOn);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return invoice;
    }

    /// <summary>Void one of the owner's issued invoices that has no payments; every item on it is cancelled (ADR-21). Refused while the room has a draft (330).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The invoice's number, such as "2026-11-001".</param>
    /// <param name="reason">Why it is voided.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the void is saved.</returns>
    public async Task VoidInvoiceAsync(Guid ownerId, string number, string reason, CancellationToken cancellationToken)
    {
        Invoice invoice = await invoices.GetAsync(ownerId, number, cancellationToken);
        Room room = await rooms.FindAsync(ownerId, invoice.RoomId, cancellationToken) ?? throw new RoomException(RoomException.RoomNotFound);
        await rooms.LoadTabAsync(room, cancellationToken);
        room.EnsureNoDraftWaits();
        invoice.Void(reason);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>
    /// Record a payment on one of the owner's issued invoices: from the tenant (positive), or back to the tenant when the invoice is
    /// negative, such as a final invoice that gives the deposit back (negative). Never past the balance (ADR-30).
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The invoice's number, such as "2026-11-001".</param>
    /// <param name="amount">The amount: positive from the tenant, negative back to the tenant.</param>
    /// <param name="paidOn">The day it was paid.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>The payment.</returns>
    public async Task<Payment> PayAsync(Guid ownerId, string number, decimal amount, DateOnly paidOn, CancellationToken cancellationToken)
    {
        Invoice invoice = await invoices.GetAsync(ownerId, number, cancellationToken);
        Payment payment = invoice.Pay(amount, paidOn);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
        return payment;
    }

    /// <summary>Remove a payment recorded by mistake on one of the owner's invoices (ADR-39).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The invoice's number, such as "2026-11-001".</param>
    /// <param name="paymentId">The payment.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the change is saved.</returns>
    public async Task RemovePaymentAsync(Guid ownerId, string number, Guid paymentId, CancellationToken cancellationToken)
    {
        Invoice invoice = await invoices.GetAsync(ownerId, number, cancellationToken);
        invoice.RemovePayment(paymentId);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>Write the owner's note on one of their invoices, at any time; it replaces the earlier note (ADR-30).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The invoice's number, such as "2026-11-001".</param>
    /// <param name="note">The note, or null or blank to remove it.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when the note is saved.</returns>
    public async Task WriteNoteAsync(Guid ownerId, string number, string? note, CancellationToken cancellationToken)
    {
        Invoice invoice = await invoices.GetAsync(ownerId, number, cancellationToken);
        invoice.WriteNote(note);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>Keep where the app saved the image of one of the owner's issued invoices (ADR-52).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The invoice's number, such as "2026-12-001".</param>
    /// <param name="fileName">The image's file name, such as "2026-12-001.png".</param>
    /// <param name="path">Its folder inside the app's folder of invoice images, such as "2026-12".</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>A task that completes when it is kept.</returns>
    public async Task RecordImageAsync(Guid ownerId, string number, string fileName, string path, CancellationToken cancellationToken)
    {
        Invoice invoice = await invoices.GetAsync(ownerId, number, cancellationToken);
        invoice.RecordImage(fileName, path);
        await SaveAsync(ownerId, invoice.Id, cancellationToken);
    }

    /// <summary>The step behind <see cref="RecordReadingAsync"/>, for a room already found; a workflow calls it too (ADR-42).</summary>
    /// <param name="room">The room.</param>
    /// <param name="typeCode">The metered charge type, such as "ELEC".</param>
    /// <param name="readOn">The day it was read.</param>
    /// <param name="value">The number on the meter.</param>
    /// <returns>The meter read.</returns>
    internal static Meter RecordReading(Room room, string typeCode, DateOnly readOn, int value)
    {
        Meter meter = room.MeterOf(room.Area.TypeOf(typeCode));
        room.EnsureNoDraftWaits();
        meter.Record(readOn, value);
        return meter;
    }

    /// <summary>The step behind <see cref="IssueInvoiceAsync"/>: issue a draft as the given invoice of its month, numbered like "2026-12-003".</summary>
    /// <param name="draft">The draft, with its items.</param>
    /// <param name="sequence">Its place among the owner's invoices of the month, from 1.</param>
    /// <param name="issuedOn">The day it is issued.</param>
    internal static void Issue(Invoice draft, int sequence, DateOnly issuedOn) =>
        draft.Issue(string.Create(CultureInfo.InvariantCulture, $"{draft.Year}-{draft.Month:00}-{sequence:000}"), issuedOn);
}
