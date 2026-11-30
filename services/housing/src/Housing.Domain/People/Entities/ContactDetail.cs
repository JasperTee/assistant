using System.Text.RegularExpressions;

namespace Housing.Domain.People.Entities;

/// <summary>
/// One way to reach a person: a kind and a value, such as [Phone] 0911111111 or [Email] a@example.com (ADR-28). A person keeps one
/// per number or address, so two phones are two contact details. The value is stored encrypted.
/// </summary>
public sealed partial class ContactDetail : Document
{
    /// <summary>Create a contact detail; the value must fit its kind.</summary>
    /// <param name="id">The document's id.</param>
    /// <param name="kind">Phone, email, Zalo or other.</param>
    /// <param name="value">The number, the address or, for other, any text.</param>
    public ContactDetail(Guid id, ContactKind kind, string value)
        : base(id)
    {
        Kind = kind;
        Change(value);
    }

    /// <summary>What kind of contact it is.</summary>
    public ContactKind Kind { get; }

    /// <summary>The number, the address or the text, as written.</summary>
    public string Value { get; private set; } = null!;

    /// <summary>Replace the value, keeping the kind; it must fit the kind.</summary>
    /// <param name="value">The new number, address or text.</param>
    public void Change(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        string trimmed = value.Trim();
        bool fits = Kind switch
        {
            ContactKind.Phone or ContactKind.Zalo => PhoneNumber().IsMatch(trimmed),
            ContactKind.Email => EmailAddress().IsMatch(trimmed),
            _ => true,
        };
        if (!fits)
        {
            throw new PersonException(PersonException.ContactValueInvalid, $"\"{trimmed}\" is not a valid {Kind}.");
        }

        Value = trimmed;
    }

    // 0 or + first, then digits only: no letters, spaces or dots
    [GeneratedRegex(@"^[0+]\d+$")]
    private static partial Regex PhoneNumber();

    // something, an @, then a domain with a dot in it
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailAddress();
}
