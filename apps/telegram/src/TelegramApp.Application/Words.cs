using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace TelegramApp.Application;

/// <summary>
/// Says the app's fixed words in the language the owner writes in (ADR-58). The LLM translates them once for each language, all together;
/// from then on they come from the app's database, so they stay the same and need no LLM. Without a translation they are said in English.
/// </summary>
/// <param name="translations">The translations kept.</param>
/// <param name="llm">The LLM.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
public sealed partial class Words(ITranslations translations, LimitedLlm llm, TimeProvider time, ILogger<Words> logger)
{
    private static readonly string[] KeptAsTheyAre = ["/status", "/workbook", "housing.xlsx"];
    private static readonly TimeSpan Pause = TimeSpan.FromHours(1);

    private readonly Dictionary<string, DateTimeOffset> _askAgainAt = [];

    private CultureInfo _language = CultureInfo.GetCultureInfo("en");
    private IReadOnlyDictionary<string, string> _known = new Dictionary<string, string>();

    /// <summary>Change the language, which also writes the figures. Without one, or with one that does not exist, it stays as it is.</summary>
    /// <param name="tag">A tag such as "fr"; "fr-CA" is taken as "fr".</param>
    public void Speak(string? tag)
    {
        CultureInfo language;
        try
        {
            language = CultureInfo.GetCultureInfo(tag ?? "", predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return;
        }

        language = language.IsNeutralCulture ? language : language.Parent;
        if (language.Name.Length > 0 && language.Name != _language.Name)
        {
            _language = language;
            _known = new Dictionary<string, string>();
        }
    }

    /// <summary>Say something without figures.</summary>
    /// <param name="english">One of <see cref="FixedWords"/>.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The words in the owner's language.</returns>
    public async Task<string> SayAsync(string english, CancellationToken cancellationToken)
    {
        if (_language.TwoLetterISOLanguageName == "en")
        {
            return english;
        }

        try
        {
            if (!_known.ContainsKey(english))
            {
                _known = await LoadAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogNotTranslated(logger, exception);
        }

        return _known.GetValueOrDefault(english, english);
    }

    /// <summary>Say something with two amounts in it.</summary>
    /// <param name="english">One of <see cref="FixedWords"/>, with {0} and {1}.</param>
    /// <param name="first">The amount for {0}.</param>
    /// <param name="second">The amount for {1}.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The words in the owner's language, the amounts written its way with two decimals.</returns>
    public async Task<string> SayAsync(string english, decimal first, decimal second, CancellationToken cancellationToken)
    {
        string words = await SayAsync(english, cancellationToken);
        return words
            .Replace("{0}", first.ToString("N2", _language), StringComparison.Ordinal)
            .Replace("{1}", second.ToString("N2", _language), StringComparison.Ordinal);
    }

    /// <summary>Say something with codes, names, amounts or days in it.</summary>
    /// <param name="phrase">The words and the values.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The words in the owner's language, an amount and a day written its way.</returns>
    public async Task<string> SayAsync(Phrase phrase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(phrase);
        string words = await SayAsync(phrase.English, cancellationToken);
        for (int index = 0; index < phrase.Values.Count; index++)
        {
            string value = phrase.Values[index] switch
            {
                decimal amount => amount.ToString("#,##0.##", _language),
                DateOnly day => day.ToString("d", _language),
                IFormattable other => other.ToString(null, _language),
                object other => other.ToString() ?? string.Empty,
            };
            words = words.Replace($"{{{index}}}", value, StringComparison.Ordinal);
        }

        return words;
    }

    // what a translation must keep: the places of the values, and the commands
    private static IEnumerable<string> Kept(string english) => Placeholder().Matches(english).Select(match => match.Value).Concat(KeptAsTheyAre.Where(part => english.Contains(part, StringComparison.Ordinal)));

    private async Task<IReadOnlyDictionary<string, string>> LoadAsync(CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, string> saved = await translations.GetAsync(_language.Name, cancellationToken);
        List<string> missing = FixedWords.All.Where(english => !saved.ContainsKey(english)).ToList();
        if (missing.Count == 0 || time.GetUtcNow() < _askAgainAt.GetValueOrDefault(_language.Name))
        {
            return saved;
        }

        // when it goes wrong, not again for a while: each try takes time, and a bad translation is paid for too
        _askAgainAt[_language.Name] = time.GetUtcNow() + Pause;

        LlmRequest request = new LlmRequest(
            $"Translate what a Telegram bot says to its owner, a landlord, from English into {_language.EnglishName}. Use polite, natural, everyday words. "
            + "Answer with one line for each line you get, in the same order, and nothing else: no numbers before the lines, no empty lines. "
            + "Keep {0}, {1} and the other numbers in braces, /status, /workbook, housing.xlsx and LLM exactly as they are.",
            string.Join('\n', missing),
            []);
        LlmReply? reply = await llm.AskAsync(request, cancellationToken);
        if (reply is null)
        {
            return saved;
        }

        string[] lines = (reply.Text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != missing.Count || missing.Zip(lines).Any(pair => Kept(pair.First).Any(part => !pair.Second.Contains(part, StringComparison.Ordinal))))
        {
            LogBadTranslation(logger);
            return saved;
        }

        Dictionary<string, string> added = missing.Zip(lines).ToDictionary(pair => pair.First, pair => pair.Second);
        await translations.SaveAsync(_language.Name, added, cancellationToken);
        return saved.Concat(added).ToDictionary();
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [LoggerMessage(LogLevel.Warning, "The fixed words could not be translated; they are said in English for now.")]
    private static partial void LogNotTranslated(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The LLM's translation of the fixed words lost a line or a figure; they are said in English for now.")]
    private static partial void LogBadTranslation(ILogger logger);
}
