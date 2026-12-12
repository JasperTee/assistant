using Microsoft.Extensions.Logging.Abstractions;

namespace TelegramApp.Application.Tests;

public class WordsTests
{
    private readonly FakeLlm _llm = new FakeLlm();
    private readonly FakeSpending _spending = new FakeSpending();
    private readonly FakeTranslations _translations = new FakeTranslations();
    private readonly FakeClock _clock = new FakeClock();

    private Words In(string language)
    {
        Words words = new Words(_translations, new LimitedLlm(_llm, _spending, 10m, _clock), _clock, NullLogger<Words>.Instance);
        words.Speak(language);
        return words;
    }

    // the LLM's part: every line with "fr:" before it
    private static string French(IEnumerable<string> lines) => string.Join('\n', lines.Select(line => "fr:" + line));

    [Fact]
    public async Task Say_English_AsWritten()
    {
        Assert.Equal(FixedWords.Running, await In("en-AU").SayAsync(FixedWords.Running, CancellationToken.None));
        Assert.Empty(_llm.Asked);
    }

    [Fact]
    public async Task Say_AnotherLanguage_TranslatedOnceAlsoAfterARestart()
    {
        _llm.Answers(French(FixedWords.All));
        Words words = In("fr");

        Assert.Equal("fr:" + FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));
        Assert.Equal("fr:" + FixedWords.Failed, await words.SayAsync(FixedWords.Failed, CancellationToken.None));
        Assert.Equal("fr:" + FixedWords.Greeting, await In("fr").SayAsync(FixedWords.Greeting, CancellationToken.None));

        Assert.Single(_llm.Asked);
        Assert.Equal(FixedWords.All.Count, _translations.Saved.Count);
    }

    [Fact]
    public async Task Say_WithAmounts_CodeWritesThemTheLanguagesWay()
    {
        _llm.Answers(French(FixedWords.All));

        Assert.Equal("fr:The LLM has used 8,10 of this month's limit of 25,00.", await In("fr").SayAsync(FixedWords.Spent, 8.1m, 25m, CancellationToken.None));
    }

    [Fact]
    public async Task Say_APhrase_CodesAsTheyAreAmountsAndDaysTheLanguagesWay()
    {
        _llm.Answers(string.Join('\n', FixedWords.All.Select(line => "vi:" + line)));
        Words words = In("vi");

        Assert.Equal("vi:Room AT1_P1: B meter from 5/12/2026, starting at 1200", await words.SayAsync(
            new Phrase(FixedWords.AddMeter, "AT1_P1", "B", new DateOnly(2026, 12, 5), 1_200), CancellationToken.None));
        Assert.Equal("vi:Area AT1, charge NET: price 1.234.567,5", await words.SayAsync(
            new Phrase(FixedWords.ChangePrice, "AT1", "NET", 1_234_567.50m), CancellationToken.None));
        Assert.Equal("Area AT1, charge NET: price 90,000", await In("en").SayAsync(new Phrase(FixedWords.ChangePrice, "AT1", "NET", 90_000m), CancellationToken.None));
    }

    [Fact]
    public async Task Say_ATranslationThatLosesAValuesPlace_English()
    {
        _llm.Answers(French(FixedWords.All).Replace("{3}", string.Empty, StringComparison.Ordinal));

        Assert.Equal(FixedWords.Running, await In("fr").SayAsync(FixedWords.Running, CancellationToken.None));
        Assert.Empty(_translations.Saved);
    }

    [Fact]
    public async Task Say_NewWordsInALaterVersion_OnlyThoseAreTranslated()
    {
        foreach (string english in FixedWords.All.Skip(1))
        {
            _translations.Saved.Add("fr:" + english, "kept");
        }

        _llm.Answers("fr:/status /workbook");

        Assert.Equal("fr:/status /workbook", await In("fr").SayAsync(FixedWords.Greeting, CancellationToken.None));
        Assert.Equal(FixedWords.Greeting, Assert.Single(_llm.Asked).Message);
        Assert.Equal("kept", _translations.Saved["fr:" + FixedWords.Failed]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Say_ABadTranslation_EnglishAndAskedAgainAnHourLater(bool losesALine)
    {
        string good = French(FixedWords.All);
        _llm.Answers(losesALine ? French(FixedWords.All.SkipLast(1)) : good.Replace("{1}", "25", StringComparison.Ordinal));
        _llm.Answers(good);
        Words words = In("fr");

        Assert.Equal(FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));
        Assert.Equal(FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));
        Assert.Single(_llm.Asked);
        Assert.Empty(_translations.Saved);

        _clock.Now = _clock.Now.AddHours(1);
        Assert.Equal("fr:" + FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));
    }

    [Fact]
    public async Task Say_TheLlmDoesNotAnswerOrIsAtItsLimit_English()
    {
        Assert.Equal(FixedWords.Failed, await In("fr").SayAsync(FixedWords.Failed, CancellationToken.None));

        _spending.Months[new DateOnly(2026, 12, 1)] = 10m;
        Assert.Equal(FixedWords.Failed, await In("fr").SayAsync(FixedWords.Failed, CancellationToken.None));
        Assert.Single(_llm.Asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a language")]
    [InlineData("fr-CA")]
    public async Task Speak_NoLanguageOrTheSameOne_StaysAsItIs(string? tag)
    {
        _llm.Answers(French(FixedWords.All));
        Words words = In("fr");
        await words.SayAsync(FixedWords.Running, CancellationToken.None);

        words.Speak(tag);

        Assert.Equal("fr:" + FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));
        Assert.Single(_llm.Asked);
    }

    [Fact]
    public async Task Say_ABadTranslation_AnotherLanguageDoesNotWait()
    {
        _llm.Answers("lost");
        _llm.Answers(string.Join('\n', FixedWords.All.Select(line => "de:" + line)));
        Words words = In("fr");
        Assert.Equal(FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));

        words.Speak("de");

        Assert.Equal("de:" + FixedWords.Running, await words.SayAsync(FixedWords.Running, CancellationToken.None));
    }
}
