namespace Housing.Application.Ports;

/// <summary>The audit log; an entry is stored with the command's changes, in the same save.</summary>
public interface IAuditLog
{
    /// <summary>Add an entry; it is stored at the next save.</summary>
    /// <param name="entry">The entry.</param>
    void Add(AuditEntry entry);

    /// <summary>All the owner's audit lines.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The audit lines, oldest first.</returns>
    Task<IReadOnlyList<AuditEntry>> ListAsync(Guid ownerId, CancellationToken cancellationToken);

    /// <summary>The owner's audit lines written before a moment.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="at">The cut-off moment.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The audit lines.</returns>
    Task<IReadOnlyList<AuditEntry>> FindBeforeAsync(Guid ownerId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Delete an audit line.</summary>
    /// <param name="entry">The audit line.</param>
    void Remove(AuditEntry entry);
}
