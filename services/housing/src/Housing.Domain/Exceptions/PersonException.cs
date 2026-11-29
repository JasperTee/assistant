namespace Housing.Domain.Exceptions;

/// <summary>A rule about an owner, a tenant or their documents was broken: 20x people, 21x documents (ADR-15).</summary>
/// <param name="error">Which rule, one of the fields below.</param>
/// <param name="message">Facts the caller may not know; null to use the rule's explanation.</param>
public sealed class PersonException(HousingError error, string? message = null) : HousingException(error, message, 200)
{
    public static readonly HousingError OwnerNeedsPhone = new(201, "An owner must have a phone number.");
    public static readonly HousingError SecondContactDetail = new(202, "A person has one contact detail; change it instead of adding another.");

    public static readonly HousingError DocumentExpiresBeforeStart = new(211, "A document must expire after the day it starts.");
    public static readonly HousingError DocumentHasHolder = new(212, "An ID card, a residence registration or a contact detail is kept by one person only.");
    public static readonly HousingError LastFileLocation = new(213, "A file must keep at least one stored copy.");
}
