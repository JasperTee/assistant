using Microsoft.Extensions.Logging;

namespace TelegramApp.Application;

/// <summary>
/// The Housing bot (ADR-03, ADR-56): takes the owner's messages and answers them. Anyone else, and any group, is left without an answer.
/// </summary>
/// <param name="telegram">The bot's connection to Telegram.</param>
/// <param name="handled">The updates already taken.</param>
/// <param name="housing">The housing service.</param>
/// <param name="ownerId">The owner's Telegram user id.</param>
/// <param name="logger">The log; it never gets what a message says or who sent it.</param>
public sealed partial class HousingBot(
    ITelegram telegram, IHandledUpdates handled, IHousing housing, long ownerId, ILogger<HousingBot> logger)
{
    /// <summary>This bot's name in the app's database.</summary>
    public const string Name = "housing";

    private long? _lastReceived;

    /// <summary>Wait for messages once and answer them.</summary>
    /// <param name="cancellationToken">Stops the bot.</param>
    /// <returns>A task that completes when every message received has its answer.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<IncomingMessage> messages = await telegram.ReceiveAsync(_lastReceived, cancellationToken);
        // after an empty answer Telegram keeps nothing older, so ask for everything: the next number may be lower than the last one
        _lastReceived = null;
        foreach (IncomingMessage message in messages)
        {
            if (message.SenderId != ownerId || !message.IsPrivate)
            {
                LogStranger(logger);
            }
            else if (await handled.TryTakeAsync(Name, message.UpdateId, cancellationToken))
            {
                await AnswerAsync(message, cancellationToken);
            }

            _lastReceived = message.UpdateId;
        }
    }

    // an update is taken before it is answered: if the app stops halfway the owner gets no answer and asks again, and nothing is done twice
    private async Task AnswerAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        string reply;
        try
        {
            reply = await ReplyToAsync(message.Text?.Trim(), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, exception);
            reply = "Something went wrong. Please try again in a moment.";
        }

        await telegram.SendAsync(ownerId, reply, cancellationToken);
    }

    private async Task<string> ReplyToAsync(string? text, CancellationToken cancellationToken) => text switch
    {
        "/start" => "Hello. I look after your rented rooms. Send /status to see whether everything is running.",
        "/status" => await housing.IsUpAsync(cancellationToken)
            ? "Everything is running."
            : "I am running, but the housing service does not answer.",
        _ => "I do not understand that yet. Send /status to see whether everything is running.",
    };

    [LoggerMessage(LogLevel.Warning, "Left a message unanswered: it is not from the owner's private chat.")]
    private static partial void LogStranger(ILogger logger);

    [LoggerMessage(LogLevel.Error, "A message could not be answered.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
