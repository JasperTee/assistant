namespace Housing.Domain.Documents;

/// <summary>How to reach a person: a phone number and an email, both stored encrypted (ADR-20). A person may keep several, for example a second phone or a work email.</summary>
public sealed class ContactDetail : Document
{
    /// <summary>Create a contact detail; it needs a phone number or an email.</summary>
    /// <param name="id">The document's id.</param>
    /// <param name="phone">The phone number, or null.</param>
    /// <param name="email">The email address, or null.</param>
    public ContactDetail(Guid id, string? phone, string? email = null)
        : base(id)
    {
        Change(phone, email);
    }

    /// <summary>The phone number, or null if not known.</summary>
    public string? Phone { get; private set; }

    /// <summary>The email address, or null if not known.</summary>
    public string? Email { get; private set; }

    /// <summary>Replace the phone number and the email; at least one is needed.</summary>
    /// <param name="phone">The new phone number, or null.</param>
    /// <param name="email">The new email address, or null.</param>
    public void Change(string? phone, string? email)
    {
        if (string.IsNullOrWhiteSpace(phone) && string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("A contact detail needs a phone number or an email.", nameof(phone));
        }

        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
    }
}
