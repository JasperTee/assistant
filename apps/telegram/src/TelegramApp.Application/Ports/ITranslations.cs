namespace TelegramApp.Application.Ports;

/// <summary>The app's fixed words in other languages, each translated once (ADR-58).</summary>
public interface ITranslations
{
    /// <summary>Every translation into a language.</summary>
    /// <param name="language">The language's tag, such as "fr".</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The translations by their English words.</returns>
    Task<IReadOnlyDictionary<string, string>> GetAsync(string language, CancellationToken cancellationToken);

    /// <summary>Keep new translations.</summary>
    /// <param name="language">The language's tag.</param>
    /// <param name="translations">The translations by their English words.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when they are saved.</returns>
    Task SaveAsync(string language, IReadOnlyDictionary<string, string> translations, CancellationToken cancellationToken);
}
