namespace TelegramApp.Application.Ports;

/// <summary>One bot's connection to Telegram.</summary>
public interface ITelegram
{
    /// <summary>Wait for new messages, up to about a minute; empty when none came.</summary>
    /// <param name="after">The last update already received: Telegram forgets it and the ones before it. Null to ask for everything Telegram still keeps.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The messages, oldest first.</returns>
    Task<IReadOnlyList<IncomingMessage>> ReceiveAsync(long? after, CancellationToken cancellationToken);

    /// <summary>Send a reply to someone's private chat with the bot.</summary>
    /// <param name="userId">The Telegram user.</param>
    /// <param name="text">What to say, as plain text.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when Telegram has taken it.</returns>
    Task SendAsync(long userId, string text, CancellationToken cancellationToken);

    /// <summary>Send a reply with one button under it; pressing it reaches the bot as a <see cref="IncomingMessage.Pressed"/>.</summary>
    /// <param name="userId">The Telegram user.</param>
    /// <param name="text">What to say, as plain text.</param>
    /// <param name="label">The button's words.</param>
    /// <param name="data">What the press brings back, up to 64 bytes.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when Telegram has taken it.</returns>
    Task SendAsync(long userId, string text, string label, string data, CancellationToken cancellationToken);

    /// <summary>Send a picture saved on this machine to someone's private chat with the bot.</summary>
    /// <param name="userId">The Telegram user.</param>
    /// <param name="path">The picture's whole path.</param>
    /// <param name="caption">The words under it.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when Telegram has taken it.</returns>
    Task SendPhotoAsync(long userId, string path, string caption, CancellationToken cancellationToken);
}
