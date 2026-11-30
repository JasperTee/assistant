namespace Housing.Domain.People.Entities;

/// <summary>An ID card (căn cước công dân): every field printed on it, all stored encrypted (ADR-20). Kept by one person.</summary>
public sealed class IdentityCard : Document
{
    /// <summary>Copy an ID card.</summary>
    /// <param name="id">The document's id.</param>
    /// <param name="number">The 12-digit ID number.</param>
    /// <param name="fullName">The full name as printed.</param>
    /// <param name="birthDate">The date of birth.</param>
    /// <param name="sex">The sex as printed, such as "Nữ".</param>
    /// <param name="nationality">The nationality as printed.</param>
    /// <param name="placeOfOrigin">The place of origin (quê quán).</param>
    /// <param name="placeOfResidence">The place of permanent residence (nơi thường trú).</param>
    /// <param name="issuedOn">The day it was issued.</param>
    /// <param name="expiresOn">The last day it is valid, or null if it has no end.</param>
    public IdentityCard(
        Guid id,
        string number,
        string fullName,
        DateOnly birthDate,
        string sex,
        string nationality,
        string placeOfOrigin,
        string placeOfResidence,
        DateOnly issuedOn,
        DateOnly? expiresOn)
        : base(id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        if (expiresOn <= issuedOn)
        {
            throw new PersonException(PersonException.DocumentExpiresBeforeStart);
        }

        Number = number.Trim();
        FullName = fullName.Trim();
        BirthDate = birthDate;
        Sex = sex?.Trim() ?? string.Empty;
        Nationality = nationality?.Trim() ?? string.Empty;
        PlaceOfOrigin = placeOfOrigin?.Trim() ?? string.Empty;
        PlaceOfResidence = placeOfResidence?.Trim() ?? string.Empty;
        IssuedOn = issuedOn;
        ExpiresOn = expiresOn;
    }

    /// <summary>The ID number.</summary>
    public string Number { get; }

    /// <summary>The full name as printed.</summary>
    public string FullName { get; }

    /// <summary>The date of birth.</summary>
    public DateOnly BirthDate { get; }

    /// <summary>The sex as printed.</summary>
    public string Sex { get; }

    /// <summary>The nationality as printed.</summary>
    public string Nationality { get; }

    /// <summary>The place of origin (quê quán).</summary>
    public string PlaceOfOrigin { get; }

    /// <summary>The place of permanent residence (nơi thường trú).</summary>
    public string PlaceOfResidence { get; }

    /// <summary>The day it was issued.</summary>
    public DateOnly IssuedOn { get; }

    /// <summary>The last day it is valid, or null if it has no end.</summary>
    public DateOnly? ExpiresOn { get; }
}
