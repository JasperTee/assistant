namespace Housing.Application.Ports;

/// <summary>
/// <see cref="IUnitOfWork.SaveAsync"/> lost a race: another command saved the same unique value (an area, room or charge type code in
/// use, an invoice number) at the same moment, after this command had checked it. Nothing was saved; running the command again gives the rule's own
/// answer (ADR-46). The database's error stays behind the port, as the inner exception.
/// </summary>
/// <param name="inner">The database's error.</param>
public sealed class SaveConflictException(Exception inner)
    : Exception("Another command saved the same code or number at the same moment; nothing was saved, try again.", inner);
