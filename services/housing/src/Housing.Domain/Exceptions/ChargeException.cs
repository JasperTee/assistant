namespace Housing.Domain.Exceptions;

/// <summary>A business rule about a charge item was broken (ADR-15).</summary>
/// <param name="code">Which rule.</param>
/// <param name="message">What happened, in plain English.</param>
public sealed class ChargeException(HousingErrorCode code, string message) : HousingException(code, message);
