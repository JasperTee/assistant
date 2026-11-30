using System.Runtime.CompilerServices;

namespace Housing.Application.Services;

/// <summary>
/// What every housing use case shares, the way <see cref="HousingException"/> is shared by the rule families: each command loads
/// only what it needs through the ports, calls one domain action, then saves its changes and one audit line together (ADR-24).
/// </summary>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves a command's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public abstract class HousingService(IAuditLog auditLog, IUnitOfWork unitOfWork, TimeProvider time)
{
    /// <summary>Save the command's changes with an audit line naming the command (the calling method, without "Async").</summary>
    /// <param name="ownerId">The owner the command ran for.</param>
    /// <param name="targetId">The object the command changed or made.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <param name="command">Filled in by the compiler.</param>
    /// <returns>A task that completes when the changes are stored.</returns>
    protected Task SaveAsync(Guid ownerId, Guid targetId, CancellationToken cancellationToken, [CallerMemberName] string command = "")
    {
        string name = command.EndsWith("Async", StringComparison.Ordinal) ? command[..^"Async".Length] : command;
        auditLog.Add(new AuditEntry(Guid.CreateVersion7(), ownerId, name, targetId, time.GetUtcNow()));
        return unitOfWork.SaveAsync(cancellationToken);
    }
}
