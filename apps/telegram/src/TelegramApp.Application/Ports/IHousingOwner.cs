namespace TelegramApp.Application.Ports;

/// <summary>
/// Who the owner is in the housing service: it gives the id once, when the owner is added (ADR-46). Beside it, the owner's move-in rule
/// (APP-004, part 4b): while it is off, as when they first type their data, a new lease is only recorded; once it is on, a new lease moves
/// its tenants in.
/// </summary>
public interface IHousingOwner
{
    /// <summary>The owner's id in the housing service.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The id, or null before the owner is added.</returns>
    Task<Guid?> GetAsync(CancellationToken cancellationToken);

    /// <summary>Keep the id the housing service gave.</summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is kept.</returns>
    Task SaveAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Whether the move-in rule is on.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>True when it is on; false while it is off, and before the owner is added.</returns>
    Task<bool> MoveInsOnAsync(CancellationToken cancellationToken);

    /// <summary>Turn the move-in rule on or off; nothing happens before the owner is added.</summary>
    /// <param name="turnedOn">True to turn it on, false to turn it off.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is kept.</returns>
    Task TurnMoveInsAsync(bool turnedOn, CancellationToken cancellationToken);
}
