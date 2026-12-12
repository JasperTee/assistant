namespace TelegramApp.Infrastructure.Database;

/// <summary>The owner's id in the housing service, the one row of its table (ADR-46).</summary>
/// <param name="Id">The id the housing service gave when it added the owner.</param>
public sealed record HousingOwner(Guid Id);
