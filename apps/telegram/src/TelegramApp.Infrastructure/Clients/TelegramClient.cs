using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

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
            offset: after is { } last ? checked((int)(last + 1)) : null, timeout: WaitSeconds, allowedUpdates: [UpdateType.Message, UpdateType.CallbackQuery],
            cancellationToken: cancellationToken);
        List<IncomingMessage> messages = [];
        foreach (Update update in updates)
        {
            if (update.CallbackQuery is { } press)
            {
                await StopWaitingAsync(press, cancellationToken);
                messages.Add(new IncomingMessage(
                    update.Id, press.From.Id, press.Message?.Chat.Type == ChatType.Private, null, press.From.LanguageCode, press.Data ?? string.Empty));
            }
            else
            {
                messages.Add(new IncomingMessage(
                    update.Id, update.Message?.From?.Id ?? 0, update.Message?.Chat.Type == ChatType.Private, update.Message?.Text,
                    update.Message?.From?.LanguageCode));
            }
        }

        return messages;
    }

    /// <inheritdoc/>
    public Task SendAsync(long userId, string text, CancellationToken cancellationToken) => SendAsync(userId, text, null, cancellationToken);

    /// <inheritdoc/>
    public Task SendAsync(long userId, string text, string label, string data, CancellationToken cancellationToken) =>
        SendAsync(userId, text, new InlineKeyboardMarkup(InlineKeyboardButton.WithCallbackData(label, data)), cancellationToken);

    private async Task SendAsync(long userId, string text, InlineKeyboardMarkup? button, CancellationToken cancellationToken)
    {
        for (int start = 0, length; start < text.Length; start += length)
        {
            length = Math.Min(LongestMessage, text.Length - start);
            if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]))
            {
                length--; // an emoji is two characters: never cut between them
            }

            // the button goes under the last part
            await _bot.SendMessage(
                userId, text.Substring(start, length), replyMarkup: start + length == text.Length ? button : null, cancellationToken: cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task SendPhotoAsync(long userId, string path, string caption, CancellationToken cancellationToken)
    {
        await using FileStream file = File.OpenRead(path);
        await _bot.SendPhoto(userId, InputFile.FromStream(file, Path.GetFileName(path)), caption: caption, cancellationToken: cancellationToken);
    }

    // Telegram shows the button waiting until the bot says it has the press; a press too old to answer is still taken
    private async Task StopWaitingAsync(CallbackQuery press, CancellationToken cancellationToken)
    {
        try
        {
            await _bot.AnswerCallbackQuery(press.Id, cancellationToken: cancellationToken);
        }
        catch (ApiRequestException)
        {
        }
    }
}
