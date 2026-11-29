namespace Housing.Domain.People;

/// <summary>A person who rents a room or lives in one. A leaseholder needs a phone number; other residents do not (ADR-12).</summary>
public sealed class Tenant : Person
{
    /// <summary>Create a tenant.</summary>
    /// <param name="id">The tenant's id.</param>
    /// <param name="name">The tenant's full name.</param>
    /// <param name="phone">A phone number, or null if not known.</param>
    /// <param name="identityDocumentId">The encrypted ID card record (CCCD), if stored; the number itself is never kept on this object.</param>
    public Tenant(Guid id, string name, string? phone = null, Guid? identityDocumentId = null)
        : base(name, phone)
    {
        Id = id;
        IdentityDocumentId = identityDocumentId;
    }

    /// <summary>The tenant's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The encrypted ID card record (CCCD), or null if not stored.</summary>
    public Guid? IdentityDocumentId { get; }

    /// <summary>The current residence registration, or null if the tenant has not registered.</summary>
    public ResidenceRegistration? Registration { get; private set; }

    /// <summary>Record a residence registration; it replaces any earlier one (a move to another area needs a new registration).</summary>
    /// <param name="registeredOn">The day it was registered.</param>
    /// <param name="expiresOn">The last day it is valid; must be after the registration day.</param>
    /// <param name="documentIds">The stored photos or scans of the papers.</param>
    public void Register(DateOnly registeredOn, DateOnly expiresOn, IReadOnlyList<Guid> documentIds)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        if (expiresOn <= registeredOn)
        {
            throw new PersonException(HousingErrorCode.RegistrationExpiresBeforeStart, $"{Name}: a registration must expire after the day it was made ({registeredOn}).");
        }

        Registration = new ResidenceRegistration(registeredOn, expiresOn, [.. documentIds]);
    }
}
