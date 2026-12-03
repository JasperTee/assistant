namespace Housing.Infrastructure.Repositories;

/// <summary>Owners and their tenants in PostgreSQL; every person carries the owner they belong to (an owner belongs to themself).</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresPersonRepository(HousingDbContext db) : IPersonRepository
{
    /// <inheritdoc/>
    public Task<Owner?> FindOwnerAsync(Guid ownerId, CancellationToken cancellationToken) =>
        db.People.OfType<Owner>().SingleOrDefaultAsync(owner => owner.Id == ownerId, cancellationToken);

    /// <inheritdoc/>
    public Task<Tenant?> FindTenantAsync(Guid ownerId, Guid tenantId, CancellationToken cancellationToken) =>
        db.People.OfType<Tenant>().Include(tenant => tenant.Documents)
            .SingleOrDefaultAsync(tenant => tenant.Id == tenantId && EF.Property<Guid>(tenant, "OwnerId") == ownerId, cancellationToken);

    /// <inheritdoc/>
    public Task<Person?> FindAsync(Guid ownerId, Guid personId, CancellationToken cancellationToken) =>
        db.People.Include(person => person.Documents)
            .SingleOrDefaultAsync(person => person.Id == personId && EF.Property<Guid>(person, "OwnerId") == ownerId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Person>> FindHoldersAsync(Guid ownerId, Guid documentId, CancellationToken cancellationToken) =>
        await db.People.Include(person => person.Documents)
            .Where(person => EF.Property<Guid>(person, "OwnerId") == ownerId && person.Documents.Any(document => document.Id == documentId))
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> HasAreasOrTenantsAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.Areas.AnyAsync(area => area.OwnerId == ownerId, cancellationToken)
        || await db.People.OfType<Tenant>().AnyAsync(tenant => EF.Property<Guid>(tenant, "OwnerId") == ownerId, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Tenant>> ListTenantsAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.People.OfType<Tenant>()
            .Include(tenant => tenant.Documents).ThenInclude(document => document.Files)
            .Where(tenant => EF.Property<Guid>(tenant, "OwnerId") == ownerId)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public void Remove(Person person) => db.People.Remove(person);

    /// <inheritdoc/>
    public void Add(Owner owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        db.People.Add(owner).Property("OwnerId").CurrentValue = owner.Id;
    }

    /// <inheritdoc/>
    public void Add(Guid ownerId, Tenant tenant) => db.People.Add(tenant).Property("OwnerId").CurrentValue = ownerId;
}
