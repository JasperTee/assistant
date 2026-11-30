namespace Housing.Domain.People.Enums;

/// <summary>What kind of contact a <see cref="ContactDetail"/> holds (ADR-28).</summary>
public enum ContactKind
{
    /// <summary>A phone number: starts with 0 or +, then digits only, such as "0911111111" or "+84911111111".</summary>
    Phone,

    /// <summary>An email address: has an @ and a dot after it, such as "a@example.com".</summary>
    Email,

    /// <summary>A Zalo account, written as the phone number it was registered with.</summary>
    Zalo,

    /// <summary>Any other way to reach the person, written freely.</summary>
    Other,
}
