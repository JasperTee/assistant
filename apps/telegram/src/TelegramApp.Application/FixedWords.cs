namespace TelegramApp.Application;

/// <summary>
/// What the app says itself, in English, one line each; <see cref="Words"/> says it in the owner's language. {0} and {1} are figures, which
/// code fills in.
/// </summary>
public static class FixedWords
{
    /// <summary>The answer to /start.</summary>
    public const string Greeting = "Hello. I look after your rented rooms. Write to me in your own words, or send /status to see whether everything is running.";

    /// <summary>Housing answers.</summary>
    public const string Running = "Everything is running.";

    /// <summary>Housing does not answer.</summary>
    public const string HousingDown = "I am running, but the housing service does not answer.";

    /// <summary>What the LLM has cost this month, and the limit.</summary>
    public const string Spent = "The LLM has used {0} of this month's limit of {1}.";

    /// <summary>The LLM has nearly reached the limit.</summary>
    public const string LimitNear = "Please note: the LLM has used {0} of this month's limit of {1}. At the limit I stop understanding free text until next month; /status still works.";

    /// <summary>The LLM has reached the limit.</summary>
    public const string LimitReached = "This month's limit for the LLM is reached, so I cannot understand free text until next month. /status still works.";

    /// <summary>A photo, a sticker, a file.</summary>
    public const string TextOnly = "I can only read text for now.";

    /// <summary>The LLM had no answer.</summary>
    public const string NotUnderstood = "I did not understand that. Please say it another way.";

    /// <summary>Something broke.</summary>
    public const string Failed = "Something went wrong. Please try again in a moment.";

    /// <summary>All of them.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Greeting, Running, HousingDown, Spent, LimitNear, LimitReached, TextOnly, NotUnderstood, Failed];
}
