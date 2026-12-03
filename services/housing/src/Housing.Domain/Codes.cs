namespace Housing.Domain;

/// <summary>
/// The short codes the owner and the app use instead of ids (ADR-41): an area's, such as "AT1", a room's, such as "P1", and a charge
/// type's, such as "ELEC". A room is written with its area's code, "AT1_P1"; the underscore joins the two and is never part of a code.
/// A code has 1 to 10 letters A to Z and digits, is stored in capitals and is found whatever its case.
/// </summary>
public static class Codes
{
    /// <summary>Joins an area code and a room code, as in "AT1_P1".</summary>
    public const char Separator = '_';

    /// <summary>Check a code and give it in capitals, as it is stored.</summary>
    /// <param name="code">The code typed, such as "at1" or " P1 ".</param>
    /// <returns>The code in capitals without spaces around it, such as "AT1".</returns>
    /// <exception cref="RoomException">It is not 1 to 10 letters A to Z and digits (<see cref="RoomException.InvalidCode"/>).</exception>
    public static string Check(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        string value = code.Trim().ToUpperInvariant();
        if (value.Length is < 1 or > 10 || !value.All(char.IsAsciiLetterOrDigit))
        {
            throw new RoomException(RoomException.InvalidCode, $"\"{code}\" is not a code.");
        }

        return value;
    }

    /// <summary>Split a room's full code, such as "AT1_P1", into its area code and its room code, each checked.</summary>
    /// <param name="roomCode">The room's full code.</param>
    /// <returns>The area code and the room code, in capitals.</returns>
    /// <exception cref="RoomException">It is not two codes joined by one underscore (<see cref="RoomException.InvalidCode"/>).</exception>
    public static (string Area, string Room) Split(string roomCode)
    {
        ArgumentNullException.ThrowIfNull(roomCode);
        string[] parts = roomCode.Split(Separator);
        if (parts.Length != 2)
        {
            throw new RoomException(RoomException.InvalidCode, $"\"{roomCode}\" is not a room code such as AT1_P1.");
        }

        return (Check(parts[0]), Check(parts[1]));
    }
}
