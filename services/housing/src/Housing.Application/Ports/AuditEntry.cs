namespace Housing.Application.Ports;

/// <summary>One line of the audit log: who changed what, when. One per command that changes data.</summary>
/// <param name="Id">The entry's id.</param>
/// <param name="OwnerId">The owner the command ran for.</param>
/// <param name="Command">The use case, such as "IssueInvoice".</param>
/// <param name="TargetId">The object it changed or made.</param>
/// <param name="At">When it was saved.</param>
public sealed record AuditEntry(Guid Id, Guid OwnerId, string Command, Guid TargetId, DateTimeOffset At);
