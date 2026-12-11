using Microsoft.Extensions.Logging;

namespace TelegramApp.Application;

/// <summary>
/// The Housing bot (ADR-03, ADR-56): takes the owner's messages and answers them. Anyone else, and any group, is left without an answer.
/// </summary>
/// <param name="telegram">The bot's connection to Telegram.</param>
/// <param name="handled">The updates already taken.</param>
/// <param name="housing">The housing service.</param>
/// <param name="llm">The LLM, which turns a message into a command or answers it (ADR-58).</param>
/// <param name="words">What the app says itself.</param>
/// <param name="memory">The last messages.</param>
/// <param name="ownerId">The owner's Telegram user id.</param>
/// <param name="logger">The log; it never gets what a message says or who sent it.</param>
public sealed partial class HousingBot(
    ITelegram telegram, IHandledUpdates handled, IHousing housing, LimitedLlm llm, Words words, ShortMemory memory, long ownerId, ILogger<HousingBot> logger)
{
    /// <summary>This bot's name in the app's database.</summary>
    public const string Name = "housing";

    private const string Instructions = """
        You are the Housing bot on Telegram, the assistant of a landlord who lets rooms. You talk only with the owner.
        Answer in the language of the owner's message; when that alone does not show it, as with "ok" or a number, in the language of the conversation so far. Use plain text without markup and one to three short sentences.

        What you can do today: say whether everything is running and how much of this month's LLM limit is used. For that, call show_status; the app then writes the answer itself.
        Rooms, meter readings, invoices, payments, tenants and papers are still being built. When the owner asks for one of them, say that you cannot do it yet.
        Never say that you did, saved or sent something. Never make up a figure, a date, a code or a name.

        Between the <earlier> tags is the conversation so far, only to understand what the owner means; "App" lines name a command the app ran. Answer what is between the <message> tags.
        """;

    private static readonly LlmCommand ShowStatus = new LlmCommand(
        "show_status", "Show the owner whether the app and the housing service are running, and what the LLM has cost this month.");

    private long? _lastReceived;
    private string? _language;

    /// <summary>Wait for messages once and answer them.</summary>
    /// <param name="cancellationToken">Stops the bot.</param>
    /// <returns>A task that completes when every message received has its answer.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<IncomingMessage> messages = await telegram.ReceiveAsync(_lastReceived, cancellationToken);
        // after an empty answer Telegram keeps nothing older, so ask for everything: the next number may be lower than the last one
        _lastReceived = null;
        foreach (IncomingMessage message in messages)
        {
            if (message.SenderId != ownerId || !message.IsPrivate)
            {
                LogStranger(logger);
            }
            else if (await handled.TryTakeAsync(Name, message.UpdateId, cancellationToken))
            {
                await AnswerAsync(message, cancellationToken);
            }

            _lastReceived = message.UpdateId;
        }
    }

    // an update is taken before it is answered: if the app stops halfway the owner gets no answer and asks again, and nothing is done twice
    private async Task AnswerAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        // what the owner last wrote in; before that, the language of their Telegram
        words.Speak(_language ?? message.Language);
        string reply;
        try
        {
            reply = await ReplyToAsync(message.Text?.Trim(), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, exception);
            reply = await words.SayAsync(FixedWords.Failed, cancellationToken);
        }

        await telegram.SendAsync(ownerId, reply, cancellationToken);
        if (llm.TakeWarning())
        {
            await telegram.SendAsync(ownerId, await SpendingAsync(FixedWords.LimitNear, cancellationToken), cancellationToken);
        }
    }

    private async Task<string> ReplyToAsync(string? text, CancellationToken cancellationToken) => text switch
    {
        null or "" => await words.SayAsync(FixedWords.TextOnly, cancellationToken),
        "/start" => await words.SayAsync(FixedWords.Greeting, cancellationToken),
        "/status" => await StatusAsync(cancellationToken),
        _ => await UnderstandAsync(text, cancellationToken),
    };

    private async Task<string> UnderstandAsync(string text, CancellationToken cancellationToken)
    {
        LlmReply? answer = await llm.AskAsync(new LlmRequest(Instructions, memory.Recall(text), [ShowStatus]), cancellationToken);
        if (answer is null)
        {
            return await words.SayAsync(FixedWords.LimitReached, cancellationToken);
        }

        if (answer.Language is not null)
        {
            _language = answer.Language;
            words.Speak(_language);
        }

        memory.Remember("Owner", text);
        if (answer.Command == ShowStatus.Name)
        {
            memory.Remember("App", ShowStatus.Name);
            return await StatusAsync(cancellationToken);
        }

        string reply = answer is { Command: null, Text: { } said } ? said : await words.SayAsync(FixedWords.NotUnderstood, cancellationToken);
        memory.Remember("You", reply);
        return reply;
    }

    private async Task<string> StatusAsync(CancellationToken cancellationToken)
    {
        string running = await words.SayAsync(
            await housing.IsUpAsync(cancellationToken) ? FixedWords.Running : FixedWords.HousingDown, cancellationToken);
        return $"{running}\n{await SpendingAsync(FixedWords.Spent, cancellationToken)}";
    }

    private async Task<string> SpendingAsync(string english, CancellationToken cancellationToken) =>
        await words.SayAsync(english, await llm.SpentAsync(cancellationToken), llm.Limit, cancellationToken);

    [LoggerMessage(LogLevel.Warning, "Left a message unanswered: it is not from the owner's private chat.")]
    private static partial void LogStranger(ILogger logger);

    [LoggerMessage(LogLevel.Error, "A message could not be answered.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
