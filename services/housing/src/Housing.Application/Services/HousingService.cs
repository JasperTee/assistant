using System.Runtime.CompilerServices;

namespace Housing.Application.Services;

/// <summary>
/// What every housing use case shares, the way <see cref="HousingException"/> is shared by the rule families: each command loads
/// only what it needs through the ports, changes the data, then saves its changes and its audit lines together, once (ADR-24). A
/// small task writes one audit line; a workflow one per room it changed (ADR-42).
/// </summary>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves a command's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public abstract class HousingService(IAuditLog auditLog, IUnitOfWork unitOfWork, TimeProvider time)
{
    /// <summary>Save the command's changes with an audit line naming the command (the calling method, without "Async").</summary>
    /// <param name="ownerId">The owner the command ran for.</param>
    /// <param name="targetId">The object the command changed or made.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <param name="command">Filled in by the compiler.</param>
    /// <returns>A task that completes when the changes are stored.</returns>
    protected Task SaveAsync(Guid ownerId, Guid targetId, CancellationToken cancellationToken, [CallerMemberName] string command = "")
    {
        Audit(ownerId, targetId, command);
        return unitOfWork.SaveAsync(cancellationToken);
    }

    /// <summary>Add an audit line naming the command (the calling method, without "Async"); it is stored with the next save.</summary>
    /// <param name="ownerId">The owner the command ran for.</param>
    /// <param name="targetId">The object the command changed or made.</param>
    /// <param name="command">Filled in by the compiler.</param>
    protected void Audit(Guid ownerId, Guid targetId, [CallerMemberName] string command = "")
    {
        ArgumentNullException.ThrowIfNull(command);
        string name = command.EndsWith("Async", StringComparison.Ordinal) ? command[..^"Async".Length] : command;
        auditLog.Add(new AuditEntry(Guid.CreateVersion7(), ownerId, name, targetId, time.GetUtcNow()));
    }

    /// <summary>Save every change of the command and the audit lines added with <see cref="Audit"/>.</summary>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <returns>A task that completes when the changes are stored.</returns>
    protected Task SaveAsync(CancellationToken cancellationToken) => unitOfWork.SaveAsync(cancellationToken);

    /// <summary>Find one of the owner's areas in use by its code, such as "AT1" (ADR-41).</summary>
    /// <param name="areas">The owner's areas.</param>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, in any case.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area with its charge types.</returns>
    protected internal static async Task<Area> FindAreaAsync(IAreaRepository areas, Guid ownerId, string areaCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(areas);
        string code = Codes.Check(areaCode);
        return await areas.FindAsync(ownerId, code, cancellationToken)
            ?? throw new RoomException(RoomException.AreaNotFound, $"The owner has no area in use coded {code}.");
    }

    /// <summary>Find one of the owner's rooms in use by its full code, such as "AT1_P1" (ADR-41).</summary>
    /// <param name="rooms">The owner's rooms.</param>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, in any case.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room with its area and meters.</returns>
    protected internal static async Task<Room> FindRoomAsync(IRoomRepository rooms, Guid ownerId, string roomCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        (string area, string room) = Codes.Split(roomCode);
        return await rooms.FindAsync(ownerId, area, room, cancellationToken)
            ?? throw new RoomException(RoomException.RoomNotFound, $"The owner has no room in use coded {area}{Codes.Separator}{room}.");
    }

    /// <summary>One of the area's charge types by its code, such as "ELEC" (ADR-41).</summary>
    /// <param name="area">The area.</param>
    /// <param name="typeCode">The type's code, in any case.</param>
    /// <returns>The charge type.</returns>
    protected internal static ChargeType TypeOf(Area area, string typeCode)
    {
        ArgumentNullException.ThrowIfNull(area);
        string code = Codes.Check(typeCode);
        return area.ChargeTypes.SingleOrDefault(type => type.Code == code)
            ?? throw new InvoiceException(InvoiceException.ChargeTypeNotFound, $"{area.Code} has no charge type coded {code}.");
    }

    /// <summary>The room's meter in use for a metered charge type, such as its electricity meter (ADR-31, ADR-41).</summary>
    /// <param name="room">The room.</param>
    /// <param name="type">The metered charge type.</param>
    /// <returns>The meter in use.</returns>
    protected static Meter MeterOf(Room room, ChargeType type)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(type);
        return room.Meters.SingleOrDefault(meter => meter.ChargeTypeId == type.Id && meter.IsInUse)
            ?? throw new InvoiceException(InvoiceException.MeterNotFound, $"{room.Code} has no {type.Code} meter in use.");
    }
}
