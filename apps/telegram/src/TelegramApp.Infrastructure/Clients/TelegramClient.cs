using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramApp.Infrastructure.Clients;

/// <summary>One bot's connection to Telegram, by long polling: the app asks, so nothing of it is open to the internet (ADR-56).</summary>
/// <param name="token">The bot's token; a secret. It is part of every address the library calls, so those are never logged.</param>
/// <param name="http">The HTTP client; not one from a factory, which logs addresses.</param>
public sealed class TelegramClient(string token, HttpClient http) : ITelegram
{
    private const int WaitSeconds = 50;

    // Telegram refuses a longer message
    private const int LongestMessage = 4096;

    private readonly TelegramBotClient _bot = new TelegramBotClient(token, http);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<IncomingMessage>> ReceiveAsync(long? after, CancellationToken cancellationToken)
    {
        Update[] updates = await _bot.GetUpdates(
            offset: after is { } last ? checked((int)(last + 1)) : null, timeout: WaitSeconds, allowedUpdates: [UpdateType.Message], cancellationToken: cancellationToken);
        return updates
            .Select(update => new IncomingMessage(
                update.Id, update.Message?.From?.Id ?? 0, update.Message?.Chat.Type == ChatType.Private, update.Message?.Text,
                update.Message?.From?.LanguageCode))
            .ToList();
    }

    /// <inheritdoc/>
    public async Task SendAsync(long userId, string text, CancellationToken cancellationToken)
    {
        for (int start = 0, length; start < text.Length; start += length)
        {
            length = Math.Min(LongestMessage, text.Length - start);
            if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]))
            {
                length--; // an emoji is two characters: never cut between them
            }

            await _bot.SendMessage(userId, text.Substring(start, length), cancellationToken: cancellationToken);
        }
    }
}
