namespace TelegramApp.Infrastructure.Database;

/// <summary>The owner's id in the housing service, the one row of its table (ADR-46), and their move-in rule.</summary>
/// <param name="Id">The id the housing service gave when it added the owner.</param>
/// <param name="MoveInsOn">True once the owner turned the move-in rule on: a new lease then moves its tenants in (APP-004, part 4b).</param>
public sealed record HousingOwner(Guid Id, bool MoveInsOn = false);
