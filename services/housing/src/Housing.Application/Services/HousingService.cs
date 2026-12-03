using System.Runtime.CompilerServices;

namespace Housing.Application.Services;

/// <summary>
/// What every housing use case shares, the way <see cref="HousingException"/> is shared by the rule families: each command loads
/// only what it needs through the ports, changes the data, then saves its changes and its audit lines together, once (ADR-24). A
/// small task writes one audit line; a workflow one per room it changed (ADR-42).
/// </summary>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves a command's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public abstract class HousingService(IAuditLog auditLog, IUnitOfWork unitOfWork, TimeProvider time)
{
    /// <summary>The audit log the command writes to; the purge also reads and deletes old lines through it (ADR-43).</summary>
    protected IAuditLog AuditLog { get; } = auditLog;

    /// <summary>Save the command's changes with an audit line naming the command (the calling method, without "Async").</summary>
    /// <param name="ownerId">The owner the command ran for.</param>
    /// <param name="targetId">The object the command changed or made.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <param name="command">Filled in by the compiler.</param>
    /// <returns>A task that completes when the changes are stored.</returns>
    protected Task SaveAsync(Guid ownerId, Guid targetId, CancellationToken cancellationToken, [CallerMemberName] string command = "")
    {
        Audit(ownerId, targetId, command);
        return unitOfWork.SaveAsync(cancellationToken);
    }

    /// <summary>Add an audit line naming the command (the calling method, without "Async"); it is stored with the next save.</summary>
    /// <param name="ownerId">The owner the command ran for.</param>
    /// <param name="targetId">The object the command changed or made.</param>
    /// <param name="command">Filled in by the compiler.</param>
    protected void Audit(Guid ownerId, Guid targetId, [CallerMemberName] string command = "")
    {
        ArgumentNullException.ThrowIfNull(command);
        string name = command.EndsWith("Async", StringComparison.Ordinal) ? command[..^"Async".Length] : command;
        AuditLog.Add(new AuditEntry(Guid.CreateVersion7(), ownerId, name, targetId, time.GetUtcNow()));
    }

    /// <summary>Save every change of the command and the audit lines added with <see cref="Audit"/>.</summary>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <returns>A task that completes when the changes are stored.</returns>
    protected Task SaveAsync(CancellationToken cancellationToken) => unitOfWork.SaveAsync(cancellationToken);
}
