namespace Housing.Domain.Exceptions;

/// <summary>A rule about a room, its residents or its leases was broken: 10x rooms, 11x leases (ADR-15).</summary>
/// <param name="error">Which rule, one of the fields below.</param>
/// <param name="message">Facts the caller may not know; null to use the rule's explanation.</param>
public sealed class RoomException(HousingError error, string? message = null) : HousingException(error, message, 100)
{
    public static readonly HousingError DuplicateRoomName = new(101, "A room name must be unique within its area.");
    public static readonly HousingError RoomAlreadyLet = new(102, "A room can have only one lease in force at a time.");
    public static readonly HousingError NoLeaseInForce = new(103, "The room has no lease in force, so there is nothing to end.");
    public static readonly HousingError LeaseStartsBeforeLastEnded = new(104, "A new lease cannot start before the room's last lease ended.");
    public static readonly HousingError ResidentLivesElsewhere = new(105, "A person can live in only one room at a time.");
    public static readonly HousingError ResidentNotFound = new(106, "The person does not live in this room, so they cannot move out of it.");

    public static readonly HousingError HolderNeedsPhone = new(111, "The person named on a lease must have a phone number.");
    public static readonly HousingError LeaseEndsBeforeStart = new(112, "A lease must end after the day it starts.");
    public static readonly HousingError LeaseAlreadyEnded = new(113, "The lease has already ended.");
    public static readonly HousingError LeaseNotEnded = new(114, "A deposit can be given back only after the lease has ended.");
    public static readonly HousingError DepositAlreadyReturned = new(115, "A lease's deposit can be given back only once.");
}
