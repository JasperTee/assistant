namespace Housing.Domain.Exceptions;

/// <summary>A business rule about an area's rooms or charge items was broken (ADR-15).</summary>
/// <param name="code">Which rule.</param>
/// <param name="message">What happened, in plain English.</param>
public sealed class AreaException(HousingErrorCode code, string message) : HousingException(code, message);
