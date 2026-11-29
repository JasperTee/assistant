namespace Housing.Domain.Exceptions;

/// <summary>A rule about an owner or a tenant was broken: 2xx (ADR-15).</summary>
/// <param name="error">Which rule, one of the fields below.</param>
/// <param name="message">What happened, in plain English.</param>
public sealed class PersonException(HousingError error, string message) : HousingException(error, message, 200)
{
    public static readonly HousingError OwnerNeedsPhone = new(201, "An owner must have a phone number.");
    public static readonly HousingError RegistrationExpiresBeforeStart = new(202, "A residence registration must expire after the day it was made.");
}
