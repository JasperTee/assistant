namespace Housing.Domain.Exceptions;

/// <summary>A rule about an owner or a tenant was broken; codes 2xx (ADR-15).</summary>
/// <param name="code">Which rule, 200 to 299.</param>
/// <param name="message">What happened, in plain English.</param>
public sealed class PersonException(HousingErrorCode code, string message) : HousingException(code, message, 200);
