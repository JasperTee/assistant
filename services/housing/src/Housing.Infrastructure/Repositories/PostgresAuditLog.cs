namespace Housing.Infrastructure.Repositories;

/// <summary>The audit log in PostgreSQL (<c>audit_entries</c>), saved with the command's changes.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresAuditLog(HousingDbContext db) : IAuditLog
{
    /// <inheritdoc/>
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditEntry>> ListAsync(Guid ownerId, CancellationToken cancellationToken) =>
        await db.AuditEntries.Where(entry => entry.OwnerId == ownerId).OrderBy(entry => entry.At).ThenBy(entry => entry.Id).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AuditEntry>> FindBeforeAsync(Guid ownerId, DateTimeOffset at, CancellationToken cancellationToken) =>
        await db.AuditEntries.Where(entry => entry.OwnerId == ownerId && entry.At < at).ToListAsync(cancellationToken);

    /// <inheritdoc/>
    public void Remove(AuditEntry entry) => db.AuditEntries.Remove(entry);
}
