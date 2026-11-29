namespace Housing.Domain.People;

/// <summary>A landlord. Every area belongs to one owner, and each owner sees only their own data (ADR-11).</summary>
public sealed class Owner : Person
{
    /// <summary>Create an owner; the phone number is required.</summary>
    /// <param name="id">The owner's id.</param>
    /// <param name="name">The owner's full name.</param>
    /// <param name="phone">The owner's phone number.</param>
    public Owner(Guid id, string name, string phone)
        : base(name, phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            throw new PersonException(HousingErrorCode.OwnerNeedsPhone, $"{Name} is an owner, so a phone number is required.");
        }

        Id = id;
    }

    /// <summary>The owner's id; never shown to users.</summary>
    public Guid Id { get; }
}
