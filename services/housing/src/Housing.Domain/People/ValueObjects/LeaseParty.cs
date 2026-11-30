namespace Housing.Domain.People.ValueObjects;

/// <summary>One side of a lease as written on the paper: the landlord (party A) or the renter (party B). Every field is stored encrypted (ADR-20).</summary>
/// <param name="Name">The full name.</param>
/// <param name="IdentityNumber">The ID card number.</param>
/// <param name="Phone">The phone number.</param>
/// <param name="Address">The permanent address.</param>
/// <param name="BirthDate">The date of birth, if written.</param>
public sealed record LeaseParty(string Name, string IdentityNumber, string Phone, string Address, DateOnly? BirthDate = null);
