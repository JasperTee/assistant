namespace Housing.Domain.Exceptions;

/// <summary>A business rule about a room's lease or residents was broken (ADR-15).</summary>
/// <param name="code">Which rule.</param>
/// <param name="message">What happened, in plain English.</param>
public sealed class RoomException(HousingErrorCode code, string message) : HousingException(code, message);
