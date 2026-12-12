namespace TelegramApp.Application.Ports;

/// <summary>One thing that reached a bot: a message or a button pressed.</summary>
/// <param name="UpdateId">Telegram's number for it, the same when it is delivered again. Not always higher than the one before: after a quiet week Telegram starts from a random number.</param>
/// <param name="SenderId">The Telegram user who sent it, or 0 when Telegram names nobody.</param>
/// <param name="IsPrivate">True in a private chat with the bot, false in a group or a channel.</param>
/// <param name="Text">The words, or null for anything else (a photo, a sticker).</param>
/// <param name="Language">The language of the sender's Telegram, as a tag such as "fr", or null when Telegram does not say.</param>
/// <param name="Pressed">For a button pressed under one of the bot's messages, what the button brings back; otherwise null.</param>
public sealed record IncomingMessage(long UpdateId, long SenderId, bool IsPrivate, string? Text, string? Language, string? Pressed = null);
