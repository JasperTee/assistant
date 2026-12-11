namespace TelegramApp.Infrastructure.Database;

/// <summary>The translations of the app's fixed words, in the app's database.</summary>
/// <param name="contexts">Makes a context for each call.</param>
public sealed class PostgresTranslations(IDbContextFactory<TelegramDbContext> contexts) : ITranslations
{
    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, string>> GetAsync(string language, CancellationToken cancellationToken)
    {
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        return await db.Translations.AsNoTracking()
            .Where(translation => translation.Language == language)
            .ToDictionaryAsync(translation => translation.English, translation => translation.Text, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task SaveAsync(string language, IReadOnlyDictionary<string, string> translations, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(translations);
        await using TelegramDbContext db = await contexts.CreateDbContextAsync(cancellationToken);
        db.Translations.AddRange(translations.Select(pair => new Translation(language, pair.Key, pair.Value)));
        await db.SaveChangesAsync(cancellationToken);
    }
}
