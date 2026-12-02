namespace Housing.Domain.People.Entities;

/// <summary>
/// A temporary residence registration: every field on the paper (ADR-20). Kept by one person. Personal fields are
/// stored encrypted; the end date stays readable so the app can list registrations that expire soon.
/// </summary>
public sealed class ResidenceRegistration : Document
{
    /// <summary>Copy a residence registration.</summary>
    /// <param name="id">The document's id.</param>
    /// <param name="lastName">The registered person's family name.</param>
    /// <param name="firstName">The registered person's given name with any middle name.</param>
    /// <param name="identityNumber">The person's ID number.</param>
    /// <param name="birthDate">The person's date of birth.</param>
    /// <param name="address">The registered address.</param>
    /// <param name="startOn">The first day of the registration.</param>
    /// <param name="expiresOn">The last day it is valid; after the first day.</param>
    /// <param name="registeredBy">The office that registered it, such as the ward police.</param>
    /// <param name="confirmedOn">The day the office confirmed it.</param>
    public ResidenceRegistration(
        Guid id,
        string lastName,
        string firstName,
        string identityNumber,
        DateOnly birthDate,
        string address,
        DateOnly startOn,
        DateOnly expiresOn,
        string registeredBy,
        DateOnly confirmedOn)
        : base(id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lastName);
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        if (expiresOn <= startOn)
        {
            throw new PersonException(PersonException.DocumentExpiresBeforeStart);
        }

        LastName = lastName.Trim();
        FirstName = firstName.Trim();
        IdentityNumber = identityNumber?.Trim() ?? string.Empty;
        BirthDate = birthDate;
        Address = address.Trim();
        StartOn = startOn;
        ExpiresOn = expiresOn;
        RegisteredBy = registeredBy?.Trim() ?? string.Empty;
        ConfirmedOn = confirmedOn;
    }

    /// <summary>The registered person's family name.</summary>
    public string LastName { get; }

    /// <summary>The registered person's given name with any middle name.</summary>
    public string FirstName { get; }

    /// <summary>The person's ID number.</summary>
    public string IdentityNumber { get; }

    /// <summary>The person's date of birth.</summary>
    public DateOnly BirthDate { get; }

    /// <summary>The registered address.</summary>
    public string Address { get; }

    /// <summary>The first day of the registration.</summary>
    public DateOnly StartOn { get; }

    /// <summary>The last day it is valid.</summary>
    public DateOnly ExpiresOn { get; }

    /// <summary>The office that registered it.</summary>
    public string RegisteredBy { get; }

    /// <summary>The day the office confirmed it.</summary>
    public DateOnly ConfirmedOn { get; }
}
