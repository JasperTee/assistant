namespace TelegramApp.Infrastructure.Database;

/// <summary>One of the app's fixed words in another language.</summary>
/// <param name="Language">The language's tag.</param>
/// <param name="English">The words in the code.</param>
/// <param name="Text">What the app says instead.</param>
public sealed record Translation(string Language, string English, string Text);
