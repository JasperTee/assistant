namespace Housing.Domain.Models;

/// <summary>A person who rents a room under a lease.</summary>
/// <param name="id">The tenant's id.</param>
/// <param name="name">The tenant's full name.</param>
/// <param name="phone">A phone number, if known.</param>
public sealed class Tenant(Guid id, string name, string? phone = null) : Person(id, name, phone);
