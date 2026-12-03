namespace Housing.Application.Ports;

/// <summary>
/// Every "find it, or say it is not there" of the Application ring, written once (ADR-41): the small tasks and the workflows find an
/// area, a room, an invoice, a charge type, a meter or a draft the same way, by the codes and numbers the app sends.
/// </summary>
public static class Lookups
{
    /// <summary>Find one of the owner's areas in use by its code, such as "AT1".</summary>
    /// <param name="areas">The owner's areas.</param>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, in any case.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area with its charge types.</returns>
    /// <exception cref="RoomException">The owner has no area in use with this code (<see cref="RoomException.AreaNotFound"/>).</exception>
    public static async Task<Area> GetAsync(this IAreaRepository areas, Guid ownerId, string areaCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(areas);
        string code = Codes.Check(areaCode);
        return await areas.FindAsync(ownerId, code, cancellationToken)
            ?? throw new RoomException(RoomException.AreaNotFound, $"The owner has no area in use coded {code}.");
    }

    /// <summary>Find one of the owner's rooms in use by its full code, such as "AT1_P1".</summary>
    /// <param name="rooms">The owner's rooms.</param>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, in any case.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room with its area and meters.</returns>
    /// <exception cref="RoomException">The owner has no room in use with this code (<see cref="RoomException.RoomNotFound"/>).</exception>
    public static async Task<Room> GetAsync(this IRoomRepository rooms, Guid ownerId, string roomCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        (string area, string room) = Codes.Split(roomCode);
        return await rooms.FindAsync(ownerId, area, room, cancellationToken)
            ?? throw new RoomException(RoomException.RoomNotFound, $"The owner has no room in use coded {area}{Codes.Separator}{room}.");
    }

    /// <summary>Find one of the owner's issued or voided invoices by its number, such as "2026-11-001".</summary>
    /// <param name="invoices">The owner's invoices.</param>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The number.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoice with its items and payments.</returns>
    /// <exception cref="InvoiceException">The owner has no invoice with this number (<see cref="InvoiceException.InvoiceNotFound"/>).</exception>
    public static async Task<Invoice> GetAsync(this IInvoiceRepository invoices, Guid ownerId, string number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoices);
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        return await invoices.FindAsync(ownerId, number.Trim(), cancellationToken)
            ?? throw new InvoiceException(InvoiceException.InvoiceNotFound, $"The owner has no invoice numbered {number.Trim()}.");
    }

    /// <summary>One of the area's charge types by its code, such as "ELEC".</summary>
    /// <param name="area">The area, with its charge types.</param>
    /// <param name="typeCode">The type's code, in any case.</param>
    /// <returns>The charge type.</returns>
    /// <exception cref="InvoiceException">The area has no type with this code (<see cref="InvoiceException.ChargeTypeNotFound"/>).</exception>
    public static ChargeType TypeOf(this Area area, string typeCode)
    {
        ArgumentNullException.ThrowIfNull(area);
        string code = Codes.Check(typeCode);
        return area.ChargeTypes.SingleOrDefault(type => type.Code == code)
            ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound, $"{area.Code} has no charge type coded {code}.");
    }

    /// <summary>The room's meter in use for a metered charge type, such as its electricity meter (ADR-31).</summary>
    /// <param name="room">The room, with its meters.</param>
    /// <param name="type">The metered charge type.</param>
    /// <returns>The meter in use.</returns>
    /// <exception cref="InvoiceException">The room has no meter in use for the type (<see cref="InvoiceException.MeterNotFound"/>).</exception>
    public static Meter MeterOf(this Room room, ChargeType type)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(type);
        return room.Meters.SingleOrDefault(meter => meter.ChargeTypeId == type.Id && meter.IsInUse)
            ?? throw new InvoiceException(InvoiceException.MeterNotFound, $"{room.Code} has no {type.Code} meter in use.");
    }

    /// <summary>The room's draft for a period; its drafts must be loaded (with its tab or for an invoice).</summary>
    /// <param name="room">The room.</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in.</param>
    /// <returns>The draft.</returns>
    /// <exception cref="InvoiceException">The room has no draft for the period (<see cref="InvoiceException.InvoiceNotFound"/>).</exception>
    public static Invoice DraftOf(this Room room, int year, int month)
    {
        ArgumentNullException.ThrowIfNull(room);
        return room.Invoices.SingleOrDefault(invoice => invoice.Status == InvoiceStatus.Draft && invoice.Year == year && invoice.Month == month)
            ?? throw new InvoiceException(InvoiceException.InvoiceNotFound, $"{room.Code} has no draft for {month}/{year}.");
    }
}
