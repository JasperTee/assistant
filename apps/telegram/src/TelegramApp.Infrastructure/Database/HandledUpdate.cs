namespace TelegramApp.Infrastructure.Database;

/// <summary>An update a bot has taken.</summary>
/// <param name="Bot">The bot's name.</param>
/// <param name="UpdateId">Telegram's number for it, one series per bot.</param>
/// <param name="TakenAt">When.</param>
public sealed record HandledUpdate(string Bot, long UpdateId, DateTimeOffset TakenAt);
