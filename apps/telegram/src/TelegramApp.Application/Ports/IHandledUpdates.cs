namespace TelegramApp.Application.Ports;

/// <summary>The updates each bot has taken, kept across restarts, so one that Telegram delivers again is not done twice (ADR-56).</summary>
public interface IHandledUpdates
{
    /// <summary>Take an update, before anything is done with it.</summary>
    /// <param name="bot">The bot that received it.</param>
    /// <param name="updateId">Telegram's number for it.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>True the first time, false when it was taken before.</returns>
    Task<bool> TryTakeAsync(string bot, long updateId, CancellationToken cancellationToken);
}
