namespace Housing.Domain.People;

/// <summary>A rule about an owner, a tenant or their documents was broken: 20x people, 21x documents (ADR-15).</summary>
/// <param name="error">Which rule, one of the fields below.</param>
/// <param name="message">Facts the caller may not know; null to use the rule's explanation.</param>
public sealed class PersonException(HousingError error, string? message = null) : HousingException(error, message, 200)
{
    public static readonly HousingError OwnerNeedsPhone = new HousingError(201, "An owner must have a contact detail of kind phone.");
    public static readonly HousingError PersonNotFound = new HousingError(203, "The owner has no tenant with this id, or there is no such owner.");
    public static readonly HousingError TenantLivesInRoom = new HousingError(204, "A tenant who lives in a room cannot be removed; move them out first.");
    public static readonly HousingError TenantOnLeaseInForce = new HousingError(205, "A tenant on a lease in force cannot be removed; end the lease first.");
    public static readonly HousingError OwnerHasData = new HousingError(206, "An owner can be removed only when they have no area and no tenant.");

    public static readonly HousingError DocumentExpiresBeforeStart = new HousingError(211, "A document must expire after the day it starts.");
    public static readonly HousingError DocumentHasHolder = new HousingError(212, "An ID card, a residence registration or a contact detail is kept by one person only.");
    public static readonly HousingError LastFileLocation = new HousingError(213, "A file must keep at least one stored copy.");
    public static readonly HousingError DocumentNotFound = new HousingError(214, "Neither the owner nor their tenants keep a document of this kind with this id.");
    public static readonly HousingError FileNotFound = new HousingError(215, "The document has no file with this id.");
    public static readonly HousingError ContactValueInvalid = new HousingError(216, "A phone or Zalo number starts with 0 or + and has digits only; an email has an @ and a dot after it.");
}
