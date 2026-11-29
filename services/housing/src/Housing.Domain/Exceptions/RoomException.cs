namespace Housing.Domain.Exceptions;

/// <summary>A rule about a room, its residents or its leases was broken; codes 1xx (ADR-15).</summary>
/// <param name="code">Which rule, 100 to 199.</param>
/// <param name="message">What happened, in plain English.</param>
public sealed class RoomException(HousingErrorCode code, string message) : HousingException(code, message, 100);
