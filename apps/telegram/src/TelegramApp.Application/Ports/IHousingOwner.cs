namespace TelegramApp.Application.Ports;

/// <summary>Who the owner is in the housing service: it gives the id once, when the owner is added (ADR-46).</summary>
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
}
