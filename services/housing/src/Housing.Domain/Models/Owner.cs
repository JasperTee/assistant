namespace Housing.Domain.Models;

/// <summary>A landlord. Every area belongs to one owner, and each owner sees only their own data (ADR-11).</summary>
public sealed class Owner : Person
{
    /// <summary>Create an owner; the phone number is required.</summary>
    /// <param name="id">The owner's id (Guid v7).</param>
    /// <param name="name">The owner's full name.</param>
    /// <param name="phone">The owner's phone number.</param>
    public Owner(Guid id, string name, string phone)
        : base(id, name, phone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phone);
    }
}
