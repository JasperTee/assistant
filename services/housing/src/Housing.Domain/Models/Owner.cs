namespace Housing.Domain.Models;

/// <summary>The owner of a house; pays for shared costs and for an empty room's usage (ADR-09).</summary>
/// <param name="id">The owner's id.</param>
/// <param name="name">The owner's full name.</param>
/// <param name="phone">A phone number, if known.</param>
public sealed class Owner(Guid id, string name, string? phone = null) : Person(id, name, phone);
