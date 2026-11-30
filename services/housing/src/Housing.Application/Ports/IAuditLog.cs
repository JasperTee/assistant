namespace Housing.Application.Ports;

/// <summary>The audit log; an entry is stored with the command's changes, in the same save.</summary>
public interface IAuditLog
{
    /// <summary>Add an entry; it is stored at the next save.</summary>
    /// <param name="entry">The entry.</param>
    void Add(AuditEntry entry);
}
