namespace Housing.Domain.Models;

/// <summary>A person in the housing area: an owner or a tenant. Tenants do not sign in, so this is not a user account (ADR-12).</summary>
public abstract class Person
{
    /// <summary>Create a person; the name must not be empty.</summary>
    /// <param name="id">The person's id (Guid v7).</param>
    /// <param name="name">The person's full name.</param>
    /// <param name="phone">A phone number, or null if not known.</param>
    protected Person(Guid id, string name, string? phone)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Id = id;
        Name = name.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    }

    /// <summary>The person's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The person's full name.</summary>
    public string Name { get; }

    /// <summary>A phone number, or null if not known.</summary>
    public string? Phone { get; }
}
