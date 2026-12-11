namespace TelegramApp.Bot;

/// <summary>Keeps the bots running: when Telegram or the database does not answer, it waits a little and goes on.</summary>
/// <param name="housing">The Housing bot.</param>
/// <param name="logger">The log.</param>
public sealed partial class BotWorker(HousingBot housing, ILogger<BotWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await housing.RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogInterrupted(logger, exception);
                await Task.Delay(Pause, stoppingToken);
            }
        }
    }

    [LoggerMessage(LogLevel.Error, "The Housing bot was interrupted; it goes on in a moment.")]
    private static partial void LogInterrupted(ILogger logger, Exception exception);
}
