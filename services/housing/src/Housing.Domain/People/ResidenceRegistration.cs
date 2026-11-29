namespace Housing.Domain.People;

/// <summary>A tenant's temporary residence registration (tạm trú). The documents are stored encrypted and never sent to an LLM or to Telegram (ADR-11).</summary>
/// <param name="RegisteredOn">The day the registration was made.</param>
/// <param name="ExpiresOn">The last day it is valid.</param>
/// <param name="DocumentIds">The stored photos or scans of the registration papers.</param>
public sealed record ResidenceRegistration(DateOnly RegisteredOn, DateOnly ExpiresOn, IReadOnlyList<Guid> DocumentIds);
