using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace TelegramApp.Application;

/// <summary>
/// The Housing bot (ADR-03, ADR-56): takes the owner's messages and answers them. Anyone else, and any group, is left without an answer.
/// </summary>
/// <param name="telegram">The bot's connection to Telegram.</param>
/// <param name="handled">The updates already taken.</param>
/// <param name="housing">The housing service.</param>
/// <param name="workbook">The owner's Excel workbook.</param>
/// <param name="billing">The month's bills.</param>
/// <param name="images">Draws and saves the images of issued invoices.</param>
/// <param name="owners">The owner in the housing service, and their move-in rule.</param>
/// <param name="llm">The LLM, which turns a message into a command or answers it (ADR-58).</param>
/// <param name="words">What the app says itself.</param>
/// <param name="memory">The last messages.</param>
/// <param name="ownerId">The owner's Telegram user id.</param>
/// <param name="time">The clock; days are those of the server's time zone, the owner's.</param>
/// <param name="logger">The log; it never gets what a message says or who sent it.</param>
public sealed partial class HousingBot(
    ITelegram telegram, IHandledUpdates handled, IHousing housing, IWorkbook workbook, IBilling billing, IInvoiceImages images, IHousingOwner owners, LimitedLlm llm, Words words,
    ShortMemory memory, long ownerId, TimeProvider time, ILogger<HousingBot> logger)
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
        - Take the meter readings the owner sends, such as "P1 1315, P2 1042": call record_readings with every reading. Name each room by its full code and each meter by its charge type code from the <rooms> list; when a room reads one meter only, that is the one. Copy each reading exactly as written. The app saves them and shows the invoices they make; a reading sent again for a room corrects it.
        - Put a charge on a room's tab, such as a penalty, a repair or a credit: call add_charge. Copy the amount as written, in digits.
        - Show the invoices not issued yet: call show_drafts. Only the owner's button issues them; the app then sends each invoice's image.
        - Record a payment, such as "P3 paid 2 million", or money the owner paid back to a tenant: call record_payment with the amount in digits, negative when paid back. The app reads it back with a button. When the app asked which charge type the rest goes on the tab as and the owner names one, call put_rest_as.
        - Say who owes what, or only who is late: call show_unpaid.
        - Send the image of an issued invoice again: call send_invoice with its number, such as 2026-12-001, or a room's full code for the room's last one.
        Anything else about rooms, invoices, payments, tenants and papers is still being built. When the owner asks for it, say that you cannot do it yet.
        Never say that you did, saved or sent something. Never make up a figure, a date, a code or a name.

        Between the <rooms> tags are the owner's charge types by area and their rooms in use with the meters each reads. Between the <earlier> tags is the conversation so far, only to understand what the owner means; "App" lines name a command the app ran. Answer what is between the <message> tags.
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

    private static readonly LlmCommand RecordReadings = new LlmCommand(
        "record_readings",
        "Save the meter readings the owner sends and show the invoices they make.",
        """
        {"properties":{
          "readings":{"type":"array","items":{"type":"object","properties":{
            "room":{"type":"string","description":"The room's full code from the rooms list, such as AT1_P1."},
            "charge_type":{"type":"string","description":"The meter's charge type code from the rooms list, such as ELEC."},
            "value":{"type":"string","description":"The reading exactly as the owner wrote it."}},
            "required":["room","charge_type","value"]}},
          "read_on":{"type":"string","description":"The day the meters were read as yyyy-mm-dd, only when the owner names one."}},
         "required":["readings"]}
        """);

    private static readonly LlmCommand AddCharge = new LlmCommand(
        "add_charge",
        "Put a charge on a room's tab, such as a penalty, a repair or a credit; it goes on the room's next invoice.",
        """
        {"properties":{
          "room":{"type":"string","description":"The room's full code from the rooms list."},
          "charge_type":{"type":"string","description":"The charge type code from the rooms list, such as PENALTY."},
          "amount":{"type":"string","description":"The amount as the owner wrote it, in digits, negative for a credit; leave it out when the owner gives none."},
          "note":{"type":"string","description":"What it is for, in the owner's words."}},
         "required":["room","charge_type"]}
        """);

    private static readonly LlmCommand ShowDrafts = new LlmCommand("show_drafts", "Show the invoices not issued yet, with a button to issue them.");

    private static readonly LlmCommand SendInvoice = new LlmCommand(
        "send_invoice",
        "Draw and send again the image of an issued invoice.",
        """
        {"properties":{
          "invoice":{"type":"string","description":"The invoice's number, such as 2026-12-001, or a room's full code for the room's last issued invoice."}},
         "required":["invoice"]}
        """);

    private const string SavePrefix = "save:";
    private const string IssuePrefix = "issue:";
    private const string MoveInsPrefix = "move-ins:";

    // the bot writes first on a collection day from this hour of the owner's day, once
    private const int RemindFrom = 8;

    private long? _lastReceived;
    private DateOnly? _remindedOn;
    private string? _language;

    // the last button offered and its number, which it brings back: an older button does nothing. A list of changes, or the move-in rule
    // turned on (true) or off (false); a list is read under the rule as it is, so turning the rule makes it old
    private WorkbookCheck? _offered;
    private bool? _offeredMoveIns;
    private IReadOnlyList<ShownDraft>? _offeredDrafts;
    private int _offerNumber;

    // the invoices whose images go out after the answer
    private IReadOnlyList<IssuedInvoice> _toSend = [];

    /// <summary>Wait for messages once and answer them.</summary>
    /// <param name="cancellationToken">Stops the bot.</param>
    /// <returns>A task that completes when every message received has its answer.</returns>
    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await RemindAsync(cancellationToken);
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

    // on an area's collection day, which rooms to read; once a day, sent again only after a restart
    private async Task RemindAsync(CancellationToken cancellationToken)
    {
        DateOnly today = Today();
        if (_remindedOn == today || time.GetLocalNow().Hour < RemindFrom)
        {
            return;
        }

        words.Speak(_language);
        foreach (Phrase reminder in await billing.CollectionDayAsync(today, cancellationToken))
        {
            await telegram.SendAsync(ownerId, await words.SayAsync(reminder, cancellationToken), cancellationToken);
        }

        _remindedOn = today;
    }

    // an update is taken before it is answered: if the app stops halfway the owner gets no answer and asks again, and nothing is done twice
    private async Task AnswerAsync(IncomingMessage message, CancellationToken cancellationToken)
    {
        // what the owner last wrote in; before that, the language of their Telegram
        words.Speak(_language ?? message.Language);
        _toSend = [];
        (string Text, (string Label, string Data)? Button) reply;
        try
        {
            reply = message.Pressed is { } pressed ? await PressedAsync(pressed, cancellationToken) : await ReplyToAsync(message.Text?.Trim(), cancellationToken);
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
        else if (reply.Text.Length > 0)
        {
            await telegram.SendAsync(ownerId, reply.Text, cancellationToken);
        }

        foreach (IssuedInvoice invoice in _toSend)
        {
            await SendImageAsync(invoice, cancellationToken);
        }

        if (llm.TakeWarning())
        {
            await telegram.SendAsync(ownerId, await SpendingAsync(FixedWords.LimitNear, cancellationToken), cancellationToken);
        }
    }

    // draw, keep where it is, send; a failure is told and the owner asks again
    private async Task SendImageAsync(IssuedInvoice invoice, CancellationToken cancellationToken)
    {
        try
        {
            List<string> lines = [invoice.Title];
            foreach (Phrase line in invoice.Lines)
            {
                lines.Add(await words.SayAsync(line, cancellationToken));
            }

            SavedImage saved = await images.SaveAsync(invoice.Number, lines, cancellationToken);
            await billing.RecordImageAsync(invoice.Number, saved, cancellationToken);
            await telegram.SendPhotoAsync(ownerId, saved.FullPath, lines[1], cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, exception);
            await telegram.SendAsync(ownerId, await words.SayAsync(new Phrase(FixedWords.ImageFailed, invoice.Number), cancellationToken), cancellationToken);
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
        string rooms = await billing.RoomsAsync(cancellationToken);
        string asked = rooms.Length > 0 ? $"<rooms>\n{rooms}\n</rooms>\n{memory.Recall(text)}" : memory.Recall(text);
        LlmReply? answer = await llm.AskAsync(
            new LlmRequest(Instructions, asked, [ShowStatus, ReadWorkbook, TurnOnMoveIns, TurnOffMoveIns, RecordReadings, AddCharge, ShowDrafts, SendInvoice, RecordPayment, PutRestAs, ShowUnpaid]), cancellationToken);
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

        // a day the code cannot read is no answer
        if (answer.Command == RecordReadings.Name && Readings(answer.Input) is { } readings && ReadOn(Field(answer.Input, "read_on")) is { } readOn)
        {
            memory.Remember("App", RecordReadings.Name);
            return await ShowAsync(await billing.RecordAsync(readings, readOn, cancellationToken), cancellationToken);
        }

        if (answer.Command == AddCharge.Name && Field(answer.Input, "room") is { } room && Field(answer.Input, "charge_type") is { } type)
        {
            memory.Remember("App", AddCharge.Name);
            GivenCharge charge = new GivenCharge(room, type, Field(answer.Input, "amount"), Field(answer.Input, "note"));
            return await ShowAsync(await billing.AddChargeAsync(charge, Today(), cancellationToken), cancellationToken);
        }

        if (answer.Command == ShowDrafts.Name)
        {
            memory.Remember("App", ShowDrafts.Name);
            return await ShowAsync(await billing.DraftsAsync(cancellationToken), cancellationToken);
        }

        if (await PaymentAsync(answer, cancellationToken) is { } paymentReply)
        {
            return paymentReply;
        }

        if (answer.Command == SendInvoice.Name && Field(answer.Input, "invoice") is { } wanted)
        {
            memory.Remember("App", SendInvoice.Name);
            if (await billing.InvoiceAsync(wanted, cancellationToken) is not { } invoice)
            {
                return (await words.SayAsync(new Phrase(FixedWords.NoInvoice, wanted), cancellationToken), null);
            }

            _toSend = [invoice];
            return (string.Empty, null);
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

    // the problems, what was done, each draft, the rooms still waiting; the drafts under one Issue button
    private async Task<(string Text, (string Label, string Data)? Button)> ShowAsync(DraftList list, CancellationToken cancellationToken)
    {
        List<string> lines = [.. await ListAsync(list.Problems, cancellationToken)];
        foreach (Phrase done in list.Done)
        {
            lines.Add(await words.SayAsync(done, cancellationToken));
        }

        foreach (ShownDraft draft in list.Drafts)
        {
            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }

            lines.Add(await words.SayAsync(draft.Lines[0], cancellationToken));
            lines.AddRange(await ListAsync(draft.Lines.Skip(1).SkipLast(1), cancellationToken));
            lines.Add(await words.SayAsync(draft.Lines[^1], cancellationToken));
        }

        if (list.Waiting.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add(await words.SayAsync(new Phrase(FixedWords.StillWaiting, string.Join(", ", list.Waiting)), cancellationToken));
        }

        if (list.Drafts.Count == 0)
        {
            if (lines.Count == 0)
            {
                lines.Add(await words.SayAsync(FixedWords.NoDrafts, cancellationToken));
            }

            return (string.Join('\n', lines), null);
        }

        lines.Add(string.Empty);
        lines.Add(await words.SayAsync(new Phrase(FixedWords.DraftsAsk, list.Drafts.Count), cancellationToken));
        _offeredDrafts = list.Drafts;
        return (string.Join('\n', lines), (FixedWords.Issue, $"{IssuePrefix}{++_offerNumber}"));
    }

    private async Task<(string Text, (string Label, string Data)? Button)> IssueAsync(string pressed, CancellationToken cancellationToken)
    {
        if (_offeredDrafts is not { } drafts || pressed != $"{IssuePrefix}{_offerNumber}")
        {
            return (await words.SayAsync(FixedWords.DraftsOld, cancellationToken), null);
        }

        _offeredDrafts = null;
        IssuedList issued = await billing.IssueAsync(drafts, Today(), cancellationToken);
        _toSend = issued.Invoices;
        List<string> lines = [];
        if (issued.Issued.Count > 0)
        {
            lines.Add(await words.SayAsync(new Phrase(FixedWords.IssuedHeader, issued.Issued.Count), cancellationToken));
            lines.AddRange(await ListAsync(issued.Issued, cancellationToken));
        }

        if (issued.Again is not { } again)
        {
            return (string.Join('\n', lines), null);
        }

        if (again.Problems.Count == 0)
        {
            lines.Add(await words.SayAsync(FixedWords.DraftsChanged, cancellationToken));
        }

        (string text, (string Label, string Data)? button) = await ShowAsync(again, cancellationToken);
        lines.Add(text);
        return (string.Join('\n', lines), button);
    }

    private DateOnly Today() => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    private static string? Field(JsonElement? input, string name) =>
        input is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty(name, out JsonElement field)
            ? field.ValueKind switch
            {
                JsonValueKind.String => field.GetString()?.Trim() is { Length: > 0 } text ? text : null,
                JsonValueKind.Number => field.GetRawText(),
                _ => null,
            }
            : null;

    private DateOnly? ReadOn(string? named) => named is null
        ? Today()
        : DateOnly.TryParseExact(named, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day) ? day : null;

    private static List<GivenReading>? Readings(JsonElement? input)
    {
        if (input is not { ValueKind: JsonValueKind.Object } value || !value.TryGetProperty("readings", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        List<GivenReading> readings = [];
        foreach (JsonElement item in list.EnumerateArray())
        {
            if (Field(item, "room") is not { } room || Field(item, "charge_type") is not { } type || Field(item, "value") is not { } reading)
            {
                return null;
            }

            readings.Add(new GivenReading(room, type, reading));
        }

        return readings.Count > 0 ? readings : null;
    }

    private async Task<(string Text, (string Label, string Data)? Button)> PressedAsync(string pressed, CancellationToken cancellationToken)
    {
        if (pressed.StartsWith(IssuePrefix, StringComparison.Ordinal))
        {
            return await IssueAsync(pressed, cancellationToken);
        }

        if (pressed.StartsWith(PayPrefix, StringComparison.Ordinal))
        {
            return (await PayAsync(pressed, cancellationToken), null);
        }

        return (await MoveInsOrSaveAsync(pressed, cancellationToken), null);
    }

    private async Task<string> MoveInsOrSaveAsync(string pressed, CancellationToken cancellationToken)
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
