namespace Housing.Domain.Rooms;

/// <summary>A rule about a room, its residents or its leases was broken: 10x rooms, 11x leases, 12x removed rooms and areas, codes (ADR-15).</summary>
/// <param name="error">Which rule, one of the fields below.</param>
/// <param name="message">Facts the caller may not know; null to use the rule's explanation.</param>
public sealed class RoomException(HousingError error, string? message = null) : HousingException(error, message, 100)
{
    public static readonly HousingError DuplicateRoomCode = new HousingError(101, "A room code must be unique among the rooms in use of its area.");
    public static readonly HousingError RoomAlreadyLet = new HousingError(102, "A room can have only one lease in force at a time.");
    public static readonly HousingError LeaseStartsBeforeLastEnded = new HousingError(104, "A new lease cannot start before the room's last lease ended.");
    public static readonly HousingError ResidentLivesElsewhere = new HousingError(105, "A person can live in only one room at a time.");
    public static readonly HousingError ResidentNotFound = new HousingError(106, "The person does not live in this room, so they cannot move out of it.");
    public static readonly HousingError AreaNotFound = new HousingError(107, "The owner has no area in use with this code.");
    public static readonly HousingError RoomNotFound = new HousingError(108, "The owner has no room in use with this code.");
    public static readonly HousingError DuplicateAreaCode = new HousingError(109, "An area code must be unique among the owner's areas in use.");

    public static readonly HousingError LeaseInForce = new HousingError(110, "A lease in force cannot be removed; end it first.");
    public static readonly HousingError HolderNeedsPhone = new HousingError(111, "Every tenant on a lease must have a contact detail of kind phone.");
    public static readonly HousingError LeaseEndsBeforeStart = new HousingError(112, "A lease must end after the day it starts.");
    public static readonly HousingError LeaseAlreadyEnded = new HousingError(113, "The lease has already ended.");
    public static readonly HousingError LeaseAlreadySigned = new HousingError(116, "A lease lets one room and is signed only once.");
    public static readonly HousingError LeaseNotFound = new HousingError(117, "The owner has no lease with this id.");
    public static readonly HousingError RoomHasResidents = new HousingError(120, "A room can be removed only when nobody lives in it.");
    public static readonly HousingError RoomRemoved = new HousingError(121, "A removed room takes no new lease, resident, meter, price, charge or invoice.");
    public static readonly HousingError AreaHasRoomsInUse = new HousingError(122, "An area can be removed only when every room in it is removed.");
    public static readonly HousingError AreaRemoved = new HousingError(123, "A removed area takes no new room or charge type.");
    public static readonly HousingError PriceFromLease = new HousingError(125, "A room's rent and deposit come only from its lease; sign a new lease to change them.");
    public static readonly HousingError InvalidCode = new HousingError(126, "A code has 1 to 10 letters A to Z and digits, such as AT1, P1 or ELEC; a room is written with its area's code, AT1_P1.");
    public static readonly HousingError RoomNotSettled = new HousingError(127, "The last resident moves out only once every issued invoice of the room is paid and no charge waits on its tab.");
    public static readonly HousingError RoomHasNoLease = new HousingError(128, "A person is moved into or out of a room only while the room has a lease in force.");
    public static readonly HousingError LeaseholderLeavesOthers = new HousingError(129, "A tenant on the room's lease cannot leave while others still live there: give the room back, then the ones who stay sign a new lease and move in again.");
}
