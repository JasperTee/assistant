using Microsoft.Extensions.Logging;

namespace TelegramApp.Application;

/// <summary>
/// The Housing bot (ADR-03, ADR-56): takes the owner's messages and answers them. Anyone else, and any group, is left without an answer.
/// </summary>
/// <param name="telegram">The bot's connection to Telegram.</param>
/// <param name="handled">The updates already taken.</param>
/// <param name="housing">The housing service.</param>
/// <param name="workbook">The owner's Excel workbook.</param>
/// <param name="owners">The owner in the housing service, and their move-in rule.</param>
/// <param name="llm">The LLM, which turns a message into a command or answers it (ADR-58).</param>
/// <param name="words">What the app says itself.</param>
/// <param name="memory">The last messages.</param>
/// <param name="ownerId">The owner's Telegram user id.</param>
/// <param name="logger">The log; it never gets what a message says or who sent it.</param>
public sealed partial class HousingBot(
    ITelegram telegram, IHandledUpdates handled, IHousing housing, IWorkbook workbook, IHousingOwner owners, LimitedLlm llm, Words words, ShortMemory memory, long ownerId,
    ILogger<HousingBot> logger)
{
    /// <summary>This bot's name in the app's database.</summary>
    public const string Name = "housing";

    private const string Instructions = """
        You are the Housing bot on Telegram, the assistant of a landlord who lets rooms. You talk only with the owner.
        Answer in the language of the owner's message; when that alone does not show it, as with "ok" or a number, in the language of the conversation so far. Use plain text without markup and one to three short sentences.

        What you can do today:
        - Say whether everything is running and how much of this month's LLM limit is used: call show_status; the app then writes the answer itself.
        - Read the owner's Excel workbook, where they type their areas, charge types, rooms, own prices and meters: call read_workbook when they ask to read it, save it or bring it up to date. The app lists what changed and the owner saves it with a button.
        - Turn the move-in rule on or off: call turn_on_move_ins or turn_off_move_ins. The app says what it does and the owner confirms with a button.
        Anything else about rooms, meter readings, invoices, payments, tenants and papers is still being built. When the owner asks for it, say that you cannot do it yet.
        Never say that you did, saved or sent something. Never make up a figure, a date, a code or a name.

        Between the <earlier> tags is the conversation so far, only to understand what the owner means; "App" lines name a command the app ran. Answer what is between the <message> tags.
        """;

    private static readonly LlmCommand ShowStatus = new LlmCommand(
        "show_status", "Show the owner whether the app and the housing service are running, and what the LLM has cost this month.");

    private static readonly LlmCommand ReadWorkbook = new LlmCommand(
        "read_workbook", "Read the owner's Excel workbook, list what they changed in it and offer a button to save it; or bring it up to date.");

    private static readonly LlmCommand TurnOnMoveIns = new LlmCommand(
        "turn_on_move_ins",
        "Turn the move-in rule on, when the owner says they have finished entering their existing leases and data: from then on a new lease saved from the workbook moves its tenants in, with a deposit and a move-in invoice.");

    private static readonly LlmCommand TurnOffMoveIns = new LlmCommand(
        "turn_off_move_ins",
        "Turn the move-in rule off for now, when the owner wants to enter an old lease from the workbook as it is, without a deposit or a move-in invoice.");

    private const string SavePrefix = "save:";
    private const string MoveInsPrefix = "move-ins:";

    private long? _lastReceived;
    private string? _language;

    // the last button offered and its number, which it brings back: an older button does nothing. A list of changes, or the move-in rule
    // turned on (true) or off (false); a list is read under the rule as it is, so turning the rule makes it old
    private WorkbookCheck? _offered;
    private bool? _offeredMoveIns;
    private int _offerNumber;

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
        (string Text, (string Label, string Data)? Button) reply;
        try
        {
            reply = message.Pressed is { } pressed ? (await PressedAsync(pressed, cancellationToken), null) : await ReplyToAsync(message.Text?.Trim(), cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, exception);
            reply = (await words.SayAsync(FixedWords.Failed, cancellationToken), null);
        }

        if (reply.Button is { } button)
        {
            await telegram.SendAsync(ownerId, reply.Text, await words.SayAsync(button.Label, cancellationToken), button.Data, cancellationToken);
        }
        else
        {
            await telegram.SendAsync(ownerId, reply.Text, cancellationToken);
        }

        if (llm.TakeWarning())
        {
            await telegram.SendAsync(ownerId, await SpendingAsync(FixedWords.LimitNear, cancellationToken), cancellationToken);
        }
    }

    private async Task<(string Text, (string Label, string Data)? Button)> ReplyToAsync(string? text, CancellationToken cancellationToken) => text switch
    {
        null or "" => (await words.SayAsync(FixedWords.TextOnly, cancellationToken), null),
        "/start" => (await words.SayAsync(FixedWords.Greeting, cancellationToken), null),
        "/status" => (await StatusAsync(cancellationToken), null),
        "/workbook" => await CheckWorkbookAsync(cancellationToken),
        _ => await UnderstandAsync(text, cancellationToken),
    };

    private async Task<(string Text, (string Label, string Data)? Button)> UnderstandAsync(string text, CancellationToken cancellationToken)
    {
        LlmReply? answer = await llm.AskAsync(new LlmRequest(Instructions, memory.Recall(text), [ShowStatus, ReadWorkbook, TurnOnMoveIns, TurnOffMoveIns]), cancellationToken);
        if (answer is null)
        {
            return (await words.SayAsync(FixedWords.LimitReached, cancellationToken), null);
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
            return (await StatusAsync(cancellationToken), null);
        }

        if (answer.Command == ReadWorkbook.Name)
        {
            memory.Remember("App", ReadWorkbook.Name);
            return await CheckWorkbookAsync(cancellationToken);
        }

        if (answer.Command == TurnOnMoveIns.Name || answer.Command == TurnOffMoveIns.Name)
        {
            memory.Remember("App", answer.Command);
            return await OfferMoveInsAsync(answer.Command == TurnOnMoveIns.Name, cancellationToken);
        }

        string reply = answer is { Command: null, Text: { } said } ? said : await words.SayAsync(FixedWords.NotUnderstood, cancellationToken);
        memory.Remember("You", reply);
        return (reply, null);
    }

    private async Task<(string Text, (string Label, string Data)? Button)> CheckWorkbookAsync(CancellationToken cancellationToken)
    {
        _offered = null;
        WorkbookCheck check = await workbook.CheckAsync(cancellationToken);
        List<string> lines = [];
        switch (check.Answer)
        {
            case WorkbookAnswer.Problems:
                lines.Add(await words.SayAsync(FixedWords.WorkbookProblems, cancellationToken));
                lines.AddRange(await ListAsync(check.Problems, cancellationToken));
                break;
            case WorkbookAnswer.Changes:
                List<Phrase> removals = check.Changes.Where(change => change.IsRemoval).Select(change => change.Line).ToList();
                List<Phrase> others = check.Changes.Where(change => !change.IsRemoval).Select(change => change.Line).ToList();
                lines.Add(await words.SayAsync(new Phrase(FixedWords.WorkbookChanges, check.Changes.Count), cancellationToken));
                if (removals.Count > 0)
                {
                    lines.Add(string.Empty);
                    lines.Add(await words.SayAsync(new Phrase(FixedWords.WorkbookRemovals, removals.Count), cancellationToken));
                    lines.AddRange(await ListAsync(removals, cancellationToken));
                }

                if (others.Count > 0)
                {
                    lines.Add(string.Empty);
                    lines.Add(await words.SayAsync(new Phrase(FixedWords.WorkbookOthers, others.Count), cancellationToken));
                    lines.AddRange(await ListAsync(others, cancellationToken));
                }

                _offered = check;
                return (string.Join('\n', lines), (FixedWords.Save, $"{SavePrefix}{++_offerNumber}"));
            case WorkbookAnswer.Written or WorkbookAnswer.OtherSheets:
                lines.Add(await words.SayAsync(FixedWords.NothingToSave, cancellationToken));
                lines.Add(await SayWrittenAsync(check.Answer, cancellationToken));
                break;
            default:
                lines.Add(await SayWrittenAsync(check.Answer, cancellationToken));
                break;
        }

        return (string.Join('\n', lines), null);
    }

    private async Task<(string Text, (string Label, string Data)? Button)> OfferMoveInsAsync(bool on, CancellationToken cancellationToken)
    {
        if (await owners.GetAsync(cancellationToken) is null)
        {
            return (await words.SayAsync(FixedWords.MoveInsNoOwner, cancellationToken), null);
        }

        if (await owners.MoveInsOnAsync(cancellationToken) == on)
        {
            return (await words.SayAsync(on ? FixedWords.MoveInsAlreadyOn : FixedWords.MoveInsAlreadyOff, cancellationToken), null);
        }

        _offeredMoveIns = on;
        return (await words.SayAsync(on ? FixedWords.MoveInsAskOn : FixedWords.MoveInsAskOff, cancellationToken),
            (on ? FixedWords.TurnOn : FixedWords.TurnOff, $"{MoveInsPrefix}{++_offerNumber}"));
    }

    private async Task<string> PressedAsync(string pressed, CancellationToken cancellationToken)
    {
        if (!pressed.StartsWith(MoveInsPrefix, StringComparison.Ordinal))
        {
            return await SaveAsync(pressed, cancellationToken);
        }

        if (_offeredMoveIns is not { } on || pressed != $"{MoveInsPrefix}{_offerNumber}")
        {
            return await words.SayAsync(FixedWords.MoveInsOld, cancellationToken);
        }

        _offeredMoveIns = null;
        await owners.TurnMoveInsAsync(on, cancellationToken);
        return await words.SayAsync(on ? FixedWords.MoveInsTurnedOn : FixedWords.MoveInsTurnedOff, cancellationToken);
    }

    private async Task<string> SaveAsync(string pressed, CancellationToken cancellationToken)
    {
        WorkbookCheck? offered = _offered;
        if (offered is null || pressed != $"{SavePrefix}{_offerNumber}")
        {
            return await words.SayAsync(FixedWords.ListOld, cancellationToken);
        }

        _offered = null;
        WorkbookSaved saved = await workbook.SaveAsync(offered, cancellationToken);
        if (saved.Answer == WorkbookAnswer.Refused)
        {
            return string.Join('\n', [
                await words.SayAsync(new Phrase(FixedWords.Refused, saved.SavedCount, offered.Changes.Count), cancellationToken),
                .. await ListAsync([offered.Changes[saved.SavedCount].Line], cancellationToken),
                await words.SayAsync(new Phrase(FixedWords.Reason, saved.Reason ?? string.Empty), cancellationToken)]);
        }

        string after = await SayWrittenAsync(saved.Answer, cancellationToken);
        return saved.SavedCount == 0 ? after : $"{await words.SayAsync(new Phrase(FixedWords.Saved, saved.SavedCount), cancellationToken)}\n{after}";
    }

    private async Task<string> SayWrittenAsync(WorkbookAnswer answer, CancellationToken cancellationToken) => await words.SayAsync(
        answer switch
        {
            WorkbookAnswer.Missing => FixedWords.WorkbookMissing,
            WorkbookAnswer.Open => FixedWords.WorkbookOpen,
            WorkbookAnswer.Written => FixedWords.WorkbookWritten,
            WorkbookAnswer.OtherSheets => FixedWords.WorkbookOtherSheets,
            WorkbookAnswer.ChangedSince => FixedWords.ChangedSince,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Not an answer about the file."),
        },
        cancellationToken);

    private async Task<List<string>> ListAsync(IEnumerable<Phrase> phrases, CancellationToken cancellationToken)
    {
        List<string> lines = [];
        foreach (Phrase phrase in phrases)
        {
            lines.Add($"- {await words.SayAsync(phrase, cancellationToken)}");
        }

        return lines;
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
