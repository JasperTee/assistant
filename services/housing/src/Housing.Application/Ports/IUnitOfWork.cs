namespace Housing.Application.Ports;

/// <summary>Saves everything one command changed, all or nothing.</summary>
public interface IUnitOfWork
{
    /// <summary>Save every change made since the command started, in one transaction.</summary>
    /// <param name="cancellationToken">Stops the save.</param>
    /// <returns>A task that completes when the changes are stored.</returns>
    Task SaveAsync(CancellationToken cancellationToken);
}
