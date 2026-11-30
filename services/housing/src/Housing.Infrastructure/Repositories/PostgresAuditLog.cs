namespace Housing.Infrastructure.Repositories;

/// <summary>The audit log in PostgreSQL (<c>audit_entries</c>), saved with the command's changes.</summary>
/// <param name="db">The command's database context.</param>
public sealed class PostgresAuditLog(HousingDbContext db) : IAuditLog
{
    /// <inheritdoc/>
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);
}
