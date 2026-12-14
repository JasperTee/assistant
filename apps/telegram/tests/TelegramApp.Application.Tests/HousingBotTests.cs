using Microsoft.Extensions.Logging.Abstractions;

namespace TelegramApp.Application.Tests;

public class HousingBotTests
{
    private const long OwnerId = 1001;
    private const string AllWell = "Everything is running.\nThe LLM has used 0.00 of this month's limit of 10.00.";
    private static readonly DateOnly December = new DateOnly(2026, 12, 1);

    private readonly FakeTelegram _telegram = new FakeTelegram();
    private readonly FakeHandledUpdates _handled = new FakeHandledUpdates();
    private readonly FakeHousing _housing = new FakeHousing();
    private readonly FakeWorkbook _workbook = new FakeWorkbook();
    private readonly FakeOwners _owners = new FakeOwners();
    private readonly FakeBilling _billing = new FakeBilling();
    private readonly FakeInvoiceImages _images = new FakeInvoiceImages();
    private readonly FakeLlm _llm = new FakeLlm();
    private readonly FakeSpending _spending = new FakeSpending();
    private readonly FakeTranslations _translations = new FakeTranslations();
    private readonly FakeClock _clock = new FakeClock();

    // a new bot over the same Telegram and database, as after a restart; the LLM may cost 10 a month
    private HousingBot Start()
    {
        LimitedLlm llm = new LimitedLlm(_llm, _spending, 10m, _clock);
        Words words = new Words(_translations, llm, _clock, NullLogger<Words>.Instance);
        return new HousingBot(_telegram, _handled, _housing, _workbook, _billing, _images, _owners, llm, words, new ShortMemory(_clock), OwnerId, _clock, NullLogger<HousingBot>.Instance);
    }

    private static IncomingMessage FromOwner(long updateId, string? text, string? language = null) =>
        new IncomingMessage(updateId, OwnerId, IsPrivate: true, text, language);

    [Theory]
    [InlineData("/start", "Hello. I look after your rented rooms. Write to me in your own words, send /status to see whether everything is running, or /workbook to save what you typed in the workbook.")]
    [InlineData(" /status ", AllWell)]
    [InlineData(null, "I can only read text for now.")]
    public async Task RunOnce_FixedQuestion_AnsweredWithoutTheLlm(string? text, string expected)
    {
        _telegram.Deliver(FromOwner(1, text));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal([(OwnerId, expected)], _telegram.Sent);
        Assert.Empty(_llm.Asked);
    }

    [Fact]
    public async Task RunOnce_TheLlmAnswers_ItsWordsAreSent()
    {
        _llm.Answers("Good morning!", cost: 0.02m);
        _telegram.Deliver(FromOwner(1, "good morning"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal([(OwnerId, "Good morning!")], _telegram.Sent);
        Assert.Equal("<message>\ngood morning\n</message>", Assert.Single(_llm.Asked).Message);
        Assert.Equal(0.02m, _spending.Months[December]);
    }

    [Fact]
    public async Task RunOnce_TheLlmAsksForTheStatus_TheAppWritesTheAnswer()
    {
        _llm.Answers("It cost 99.", "show_status", 0.5m);
        _telegram.Deliver(FromOwner(1, "are you all right?"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("Everything is running.\nThe LLM has used 0.50 of this month's limit of 10.00.", Assert.Single(_telegram.Sent).Text);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("All deleted.", "delete_everything")]
    public async Task RunOnce_TheLlmHasNoAnswerOrMakesUpACommand_AskedToSayItAnotherWay(string? text, string? command)
    {
        _llm.Answers(text, command);
        _telegram.Deliver(FromOwner(1, "hm"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("I did not understand that. Please say it another way.", Assert.Single(_telegram.Sent).Text);
    }

    [Fact]
    public async Task RunOnce_ASecondMessage_TheLlmGetsTheFirstOneToo()
    {
        _llm.Answers("Hello!");
        _llm.Answers("You said hi.");
        _telegram.Deliver(FromOwner(1, "hi"), FromOwner(2, "what did I say?"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("<earlier>\nOwner: hi\nYou: Hello!\n</earlier>\n<message>\nwhat did I say?\n</message>", _llm.Asked[1].Message);
        Assert.Equal(_llm.Asked[0].Instructions, _llm.Asked[1].Instructions);
    }

    [Fact]
    public async Task RunOnce_AfterACommand_TheLlmGetsItsNameNotWhatItFound()
    {
        _llm.Answers(command: "show_status");
        _llm.Answers("You are welcome.");
        _telegram.Deliver(FromOwner(1, "all right?"), FromOwner(2, "thanks"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.StartsWith("<earlier>\nOwner: all right?\nApp: show_status\n</earlier>", _llm.Asked[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunOnce_TheLlmPasses80Percent_TheOwnerIsToldOnce()
    {
        _spending.Months[December] = 7.9m;
        _llm.Answers("One.", cost: 0.2m);
        _llm.Answers("Two.", cost: 0.2m);
        _telegram.Deliver(FromOwner(1, "a"), FromOwner(2, "b"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(3, _telegram.Sent.Count);
        Assert.StartsWith("Please note: the LLM has used 8.10 of this month's limit of 10.00.", _telegram.Sent[1].Text, StringComparison.Ordinal);
        Assert.Equal("Two.", _telegram.Sent[2].Text);
    }

    [Fact]
    public async Task RunOnce_TheLimitIsReached_TheLlmIsNotAskedUntilNextMonth()
    {
        _spending.Months[December] = 10m;
        _llm.Answers("Happy new year!");
        HousingBot bot = Start();
        _telegram.Deliver(FromOwner(1, "hello"), FromOwner(2, "/status"));
        await bot.RunOnceAsync(CancellationToken.None);
        Assert.Empty(_llm.Asked);
        Assert.StartsWith("This month's limit for the LLM is reached", _telegram.Sent[0].Text, StringComparison.Ordinal);
        Assert.Equal("Everything is running.\nThe LLM has used 10.00 of this month's limit of 10.00.", _telegram.Sent[1].Text);

        _clock.Now = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _telegram.Deliver(FromOwner(3, "hello"));
        await bot.RunOnceAsync(CancellationToken.None);

        Assert.Equal("Happy new year!", _telegram.Sent[2].Text);
    }

    [Fact]
    public async Task RunOnce_TheLlmDoesNotAnswer_TheOwnerIsTold()
    {
        _telegram.Deliver(FromOwner(1, "hello"), FromOwner(2, "/status"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(["Something went wrong. Please try again in a moment.", AllWell], _telegram.Sent.Select(sent => sent.Text));
    }

    [Fact]
    public async Task RunOnce_HousingDoesNotAnswer_SaysSo()
    {
        _housing.Up = false;
        _telegram.Deliver(FromOwner(1, "/status"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.StartsWith("I am running, but the housing service does not answer.", Assert.Single(_telegram.Sent).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunOnce_SomeoneElseOrAGroup_NoAnswer()
    {
        _telegram.Deliver(
            new IncomingMessage(1, 2002, IsPrivate: true, "/status", "fr"),
            new IncomingMessage(2, OwnerId, IsPrivate: false, "/status", "fr"),
            new IncomingMessage(3, 0, IsPrivate: false, "/status", "fr"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Empty(_telegram.Sent);
    }

    [Fact]
    public async Task RunOnce_SameUpdateAgainAfterARestart_AnsweredOnce()
    {
        _telegram.Deliver(FromOwner(7, "/status"));
        await Start().RunOnceAsync(CancellationToken.None);

        // stopped before it could tell Telegram that it has the message
        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Single(_telegram.Sent);
    }

    [Fact]
    public async Task RunOnce_NumbersStartLowerAfterAQuietWeek_StillAnswered()
    {
        HousingBot bot = Start();
        _telegram.Deliver(FromOwner(900, "/start"));
        await bot.RunOnceAsync(CancellationToken.None);
        await bot.RunOnceAsync(CancellationToken.None);

        _telegram.Deliver(FromOwner(5, "/status"));
        await bot.RunOnceAsync(CancellationToken.None);

        Assert.Equal(AllWell, _telegram.Sent[^1].Text);
        Assert.Equal(2, _telegram.Sent.Count);
    }

    [Fact]
    public async Task RunOnce_AnAnswerFails_TheOwnerIsToldAndTheNextIsAnswered()
    {
        _housing.Up = null;
        _telegram.Deliver(FromOwner(1, "/status"), FromOwner(2, "/start"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("Something went wrong. Please try again in a moment.", _telegram.Sent[0].Text);
        Assert.StartsWith("Hello.", _telegram.Sent[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunOnce_ReplyNotSent_NotDoneAgainAndTheNextIsAnswered()
    {
        HousingBot bot = Start();
        _telegram.FailsToSend = true;
        _telegram.Deliver(FromOwner(1, "/status"), FromOwner(2, "/start"));
        await Assert.ThrowsAsync<HttpRequestException>(() => bot.RunOnceAsync(CancellationToken.None));

        await bot.RunOnceAsync(CancellationToken.None);

        Assert.StartsWith("Hello.", Assert.Single(_telegram.Sent).Text, StringComparison.Ordinal);
    }

    // the LLM's translation of the fixed words: every line with the language before it
    private static string Translated(string language) => string.Join('\n', FixedWords.All.Select(line => $"{language}:{line}"));

    [Fact]
    public async Task RunOnce_TheOwnerChangesLanguage_TheFixedWordsFollow()
    {
        _llm.Answers("Bonjour !", language: "fr");
        _llm.Answers(Translated("fr"));
        _llm.Answers(command: "show_status", language: "de");
        _llm.Answers(Translated("de"));
        _llm.Answers("Salut !", language: "fr");
        _telegram.Deliver(
            FromOwner(1, "bonjour"), FromOwner(2, "/status"), FromOwner(3, "laeuft alles?"), FromOwner(4, "salut"), FromOwner(5, null), FromOwner(6, "/start"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.StartsWith("fr:Everything is running.\nfr:The LLM has used 0,02", _telegram.Sent[1].Text, StringComparison.Ordinal);
        Assert.StartsWith("de:Everything is running.", _telegram.Sent[2].Text, StringComparison.Ordinal);
        Assert.Equal("fr:" + FixedWords.TextOnly, _telegram.Sent[4].Text);
        Assert.Equal("fr:" + FixedWords.Greeting, _telegram.Sent[5].Text);
        Assert.Equal(5, _llm.Asked.Count); // each language translated once
    }

    [Fact]
    public async Task RunOnce_NothingWrittenYet_TheLanguageOfTheOwnersTelegram()
    {
        _llm.Answers(Translated("fr"));
        _llm.Answers("Good morning!", language: "en");
        _telegram.Deliver(FromOwner(1, "/start", "fr"), FromOwner(2, "good morning", "fr"), FromOwner(3, "/start", "fr"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(["fr:" + FixedWords.Greeting, "Good morning!", FixedWords.Greeting], _telegram.Sent.Select(sent => sent.Text));
    }

    private static IncomingMessage Pressed(long updateId, string data) => new IncomingMessage(updateId, OwnerId, IsPrivate: true, null, null, data);

    private WorkbookCheck Offer(params WorkbookChange[] changes) => _workbook.Check = new WorkbookCheck(WorkbookAnswer.Changes, [], changes, [1, 2]);

    private static WorkbookChange Change(string english, bool isRemoval, List<string> saved, params object[] values) =>
        new WorkbookChange(new Phrase(english, values), isRemoval, _ =>
        {
            saved.Add(english);
            return Task.CompletedTask;
        });

    [Fact]
    public async Task RunOnce_WorkbookWithChanges_ListsRemovalsFirstUnderOneButton()
    {
        List<string> saved = [];
        Offer(
            Change(FixedWords.AddArea, false, saved, "AT1", "Riverside", "1 Main Street", 5, 3),
            Change(FixedWords.RenameRoom, false, saved, "AT1_P1", "Room one"),
            Change(FixedWords.RemoveRoom, true, saved, "AT1_P9", new DateOnly(2026, 12, 10)));
        _telegram.Deliver(FromOwner(1, "/workbook"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(
            "I found 3 change(s) in the workbook. Press Save to save them all.\n\nTo remove (1):\n- Room AT1_P9, from 12/10/2026\n\n"
            + "To add or change (2):\n- Area AT1: Riverside, 1 Main Street, collection day 5, 3 day(s) to pay\n- Room AT1_P1: new name Room one",
            Assert.Single(_telegram.Sent).Text);
        Assert.Equal(("Save", "save:1"), _telegram.Buttons[0]);
        Assert.Empty(_llm.Asked);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task RunOnce_TheLlmAsksToReadTheWorkbook_TheAppReadsIt()
    {
        _llm.Answers("Saved it all.", "read_workbook");
        _llm.Answers("You are welcome.");
        _workbook.Check = new WorkbookCheck(WorkbookAnswer.Written, [], [], []);
        _telegram.Deliver(FromOwner(1, "please save what I typed"), FromOwner(2, "thanks"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("There is nothing new to save.\nThe workbook now shows everything that is saved.", _telegram.Sent[0].Text);
        Assert.Empty(_telegram.Buttons);
        Assert.StartsWith("<earlier>\nOwner: please save what I typed\nApp: read_workbook\n</earlier>", _llm.Asked[1].Message, StringComparison.Ordinal);
        Assert.Contains(_llm.Asked[0].Commands, command => command.Name == "read_workbook");
    }

    [Fact]
    public async Task RunOnce_SavePressed_SavesThatListAndSaysHowMany()
    {
        List<string> saved = [];
        WorkbookCheck offered = Offer(Change(FixedWords.AddArea, false, saved, "AT1", "R", "A", 5, 3), Change(FixedWords.RemoveArea, true, saved, "AT2", new DateOnly(2026, 12, 10)));
        _telegram.Deliver(FromOwner(1, "/workbook"), Pressed(2, "save:1"), Pressed(3, "save:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Same(offered, Assert.Single(_workbook.Saved));
        Assert.Equal([FixedWords.AddArea, FixedWords.RemoveArea], saved);
        Assert.Equal("Saved 2 change(s).\nThe workbook now shows everything that is saved.", _telegram.Sent[1].Text);
        Assert.Equal(FixedWords.ListOld, _telegram.Sent[2].Text);
    }

    [Fact]
    public async Task RunOnce_AnOlderListsButtonOrAfterARestart_SavesNothing()
    {
        Offer(Change(FixedWords.RenameArea, false, [], "AT1", "R"));
        _telegram.Deliver(FromOwner(1, "/workbook"), FromOwner(2, "/workbook"), Pressed(3, "save:1"));
        await Start().RunOnceAsync(CancellationToken.None);

        _telegram.Deliver(Pressed(4, "save:2"));
        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(("Save", "save:2"), _telegram.Buttons[1]);
        Assert.Equal([FixedWords.ListOld, FixedWords.ListOld], _telegram.Sent.Skip(2).Select(sent => sent.Text));
        Assert.Empty(_workbook.Saved);
    }

    [Fact]
    public async Task RunOnce_ProblemsOrNothingToList_NoButtonAndAnOldOneSavesNothing()
    {
        Offer(Change(FixedWords.RenameArea, false, [], "AT1", "R"));
        HousingBot bot = Start();
        _telegram.Deliver(FromOwner(1, "/workbook"));
        await bot.RunOnceAsync(CancellationToken.None);
        _workbook.Check = new WorkbookCheck(
            WorkbookAnswer.Problems, [new Phrase(FixedWords.ProblemMissing, "Rooms", 6, "Name"), new Phrase(FixedWords.ProblemTwice, "Rooms", 9, 6)], [], []);

        _telegram.Deliver(FromOwner(2, "/workbook"), Pressed(3, "save:1"));
        await bot.RunOnceAsync(CancellationToken.None);

        Assert.Equal("Please fix these in the workbook, then ask me again:\n- Rooms, row 6: please fill in \"Name\".\n- Rooms, row 9: the same as row 6.", _telegram.Sent[1].Text);
        Assert.Equal(FixedWords.ListOld, _telegram.Sent[2].Text);
        Assert.Equal([0], _telegram.Buttons.Keys);
        Assert.Empty(_workbook.Saved);
    }

    [Theory]
    [InlineData(WorkbookAnswer.Missing, FixedWords.WorkbookMissing)]
    [InlineData(WorkbookAnswer.Open, FixedWords.WorkbookOpen)]
    [InlineData(WorkbookAnswer.OtherSheets, FixedWords.NothingToSave + "\n" + FixedWords.WorkbookOtherSheets)]
    public async Task RunOnce_WorkbookNotRead_SaysWhy(WorkbookAnswer answer, string expected)
    {
        _workbook.Check = new WorkbookCheck(answer, [], [], []);
        _telegram.Deliver(FromOwner(1, "/workbook"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(expected, Assert.Single(_telegram.Sent).Text);
    }

    [Theory]
    [InlineData(WorkbookAnswer.ChangedSince, 0, FixedWords.ChangedSince)]
    [InlineData(WorkbookAnswer.Open, 0, FixedWords.WorkbookOpen)]
    [InlineData(WorkbookAnswer.OtherSheets, 2, "Saved 2 change(s).\n" + FixedWords.WorkbookOtherSheets)]
    [InlineData(WorkbookAnswer.Refused, 1, "Saved 1 of 2 change(s). The housing service refused the next one, so it and the ones after it are not saved:\n"
        + "- Room AT1_P9, from 12/10/2026\nIts reason, in English: AT1_P9 still has 1 resident(s).")]
    public async Task RunOnce_SavePressed_SaysWhatCameOfIt(WorkbookAnswer answer, int savedCount, string expected)
    {
        Offer(Change(FixedWords.RenameArea, false, [], "AT1", "R"), Change(FixedWords.RemoveRoom, true, [], "AT1_P9", new DateOnly(2026, 12, 10)));
        _workbook.Saving = new WorkbookSaved(answer, savedCount, "AT1_P9 still has 1 resident(s).");
        _telegram.Deliver(FromOwner(1, "/workbook"), Pressed(2, "save:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(expected, _telegram.Sent[1].Text);
    }

    [Fact]
    public async Task RunOnce_SomeoneElsePresses_NothingSaved()
    {
        Offer(Change(FixedWords.RenameArea, false, [], "AT1", "R"));
        _telegram.Deliver(FromOwner(1, "/workbook"), new IncomingMessage(2, 666, IsPrivate: true, null, null, "save:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Single(_telegram.Sent);
        Assert.Empty(_workbook.Saved);
    }

    [Theory]
    [InlineData("turn_on_move_ins", false, FixedWords.MoveInsAskOn, "Turn on", FixedWords.MoveInsTurnedOn)]
    [InlineData("turn_off_move_ins", true, FixedWords.MoveInsAskOff, "Turn off", FixedWords.MoveInsTurnedOff)]
    public async Task RunOnce_TheOwnerTurnsTheMoveInRule_AskedOnceThenTurnedAtTheButton(string command, bool wasOn, string asked, string label, string done)
    {
        _owners.MoveInsOn = wasOn;
        _llm.Answers("Done.", command);
        HousingBot bot = Start();
        _telegram.Deliver(FromOwner(1, "I have entered all my data"));
        await bot.RunOnceAsync(CancellationToken.None);
        Assert.Equal(asked, Assert.Single(_telegram.Sent).Text);
        Assert.Equal((label, "move-ins:1"), _telegram.Buttons[0]);
        Assert.Empty(_owners.Turned);

        _telegram.Deliver(Pressed(2, "move-ins:1"), Pressed(3, "move-ins:1"));
        await bot.RunOnceAsync(CancellationToken.None);

        Assert.Equal([!wasOn], _owners.Turned);
        Assert.Equal([done, FixedWords.MoveInsOld], _telegram.Sent.Skip(1).Select(sent => sent.Text));
        Assert.Contains(_llm.Asked[0].Commands, offered => offered.Name == command);
    }

    [Theory]
    [InlineData("turn_on_move_ins", true, FixedWords.MoveInsAlreadyOn)]
    [InlineData("turn_off_move_ins", false, FixedWords.MoveInsAlreadyOff)]
    public async Task RunOnce_TheRuleIsAlreadySo_SaysItWithoutAButton(string command, bool on, string expected)
    {
        _owners.MoveInsOn = on;
        _llm.Answers(null, command);
        _telegram.Deliver(FromOwner(1, "turn it"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(expected, Assert.Single(_telegram.Sent).Text);
        Assert.Empty(_telegram.Buttons);
    }

    [Fact]
    public async Task RunOnce_TheRuleBeforeTheOwnerIsSaved_SaveTheOwnerFirst()
    {
        _owners.Id = null;
        _llm.Answers(null, "turn_on_move_ins");
        _telegram.Deliver(FromOwner(1, "done entering"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(FixedWords.MoveInsNoOwner, Assert.Single(_telegram.Sent).Text);
        Assert.Empty(_telegram.Buttons);
    }

    [Fact]
    public async Task RunOnce_AListAndTheRuleOfferedInTurn_OnlyTheLastButtonWorks()
    {
        Offer(Change(FixedWords.RenameArea, false, [], "AT1", "R"));
        _llm.Answers(null, "turn_on_move_ins");
        _telegram.Deliver(FromOwner(1, "/workbook"), FromOwner(2, "done entering"), Pressed(3, "save:1"), FromOwner(4, "/workbook"), Pressed(5, "move-ins:2"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal([("Save", "save:1"), ("Turn on", "move-ins:2"), ("Save", "save:3")], _telegram.Buttons.Values);
        Assert.Equal(FixedWords.ListOld, _telegram.Sent[2].Text); // the list was read under the rule as it was
        Assert.Equal(FixedWords.MoveInsOld, _telegram.Sent[4].Text);
        Assert.Empty(_workbook.Saved);
        Assert.Empty(_owners.Turned);
    }

    private static readonly DateOnly Today = new DateOnly(2026, 12, 10);

    private static ShownDraft Draft(string room, string fingerprint = "a") => new ShownDraft(
        room, 2026, 12,
        [new Phrase(FixedWords.DraftHeader, room, 12, 2026), new Phrase(FixedWords.ItemPlain, "Rent", 2800000m), new Phrase(FixedWords.DraftTotal, 2800000m)],
        fingerprint);

    private const string Readings = """{"language":"en","readings":[{"room":"AT1_P1","charge_type":"ELEC","value":"1315"},{"room":"AT1_P2","charge_type":"ELEC","value":1042}]}""";

    [Fact]
    public async Task RunOnce_TheOwnerSendsReadings_SavedAtOnceAndTheDraftsShownUnderAnIssueButton()
    {
        _billing.Rooms = "AT1_P1: ELEC\nAT1_P2: ELEC";
        _billing.Answer = new DraftList([], [], [Draft("AT1_P1"), Draft("AT1_P2")], ["AT1_P3"]);
        _llm.Answers(null, "record_readings", input: Readings);
        _telegram.Deliver(FromOwner(1, "P1 1315, P2 1042"));

        await Start().RunOnceAsync(CancellationToken.None);

        (IReadOnlyList<GivenReading> readings, DateOnly readOn) = Assert.Single(_billing.Recorded);
        Assert.Equal([new GivenReading("AT1_P1", "ELEC", "1315"), new GivenReading("AT1_P2", "ELEC", "1042")], readings);
        Assert.Equal(Today, readOn);
        Assert.StartsWith("<rooms>\nAT1_P1: ELEC\nAT1_P2: ELEC\n</rooms>\n<message>", _llm.Asked[0].Message, StringComparison.Ordinal);
        Assert.Equal(
            "AT1_P1, invoice for 12/2026, not issued yet:\n- Rent: 2,800,000\nTotal: 2,800,000\n\n"
            + "AT1_P2, invoice for 12/2026, not issued yet:\n- Rent: 2,800,000\nTotal: 2,800,000\n\n"
            + "Still waiting for readings: AT1_P3.\n\n"
            + "Press Issue to issue the 2 invoice(s) above as they are. To change one, send the right reading or the charge, and I show it again.",
            Assert.Single(_telegram.Sent).Text);
        Assert.Equal(("Issue", "issue:1"), _telegram.Buttons[0]);
    }

    [Theory]
    [InlineData("2026-12-08", true)]
    [InlineData("8 December", false)]
    public async Task RunOnce_TheOwnerNamesTheDayRead_ThatDayOrNotUnderstood(string day, bool understood)
    {
        _llm.Answers(null, "record_readings", input: $$"""{"readings":[{"room":"AT1_P1","charge_type":"ELEC","value":"1315"}],"read_on":"{{day}}"}""");
        _telegram.Deliver(FromOwner(1, "P1 1315, read on the 8th"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(understood ? [new DateOnly(2026, 12, 8)] : [], _billing.Recorded.Select(recorded => recorded.ReadOn));
        Assert.Equal(understood ? FixedWords.NoDrafts : FixedWords.NotUnderstood, Assert.Single(_telegram.Sent).Text);
    }

    [Fact]
    public async Task RunOnce_ReadingsWithAProblem_ShownWithoutAButton()
    {
        _billing.Answer = new DraftList([new Phrase(FixedWords.ProblemNoMeter, "AT1_P1", "GAS")], [], [], []);
        _llm.Answers(null, "record_readings", input: Readings);
        _telegram.Deliver(FromOwner(1, "P1 gas 15"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("- AT1_P1 has no GAS meter in use.", Assert.Single(_telegram.Sent).Text);
        Assert.Empty(_telegram.Buttons);
    }

    [Fact]
    public async Task RunOnce_TheOwnerAddsAPenalty_PutOnTheTabAndSaid()
    {
        _billing.Answer = new DraftList([], [new Phrase(FixedWords.ChargeAdded, "AT1_P2", "Penalty", 300000m)], [], []);
        _llm.Answers(null, "add_charge", input: """{"room":"AT1_P2","charge_type":"PENALTY","amount":"300000","note":"late"}""");
        _telegram.Deliver(FromOwner(1, "P2 paid late, fine 300k"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal((new GivenCharge("AT1_P2", "PENALTY", "300000", "late"), Today), Assert.Single(_billing.Added));
        Assert.Equal("Put on the tab of AT1_P2: Penalty, 300,000; it goes on the room's next invoice.", Assert.Single(_telegram.Sent).Text);
        Assert.Empty(_telegram.Buttons);
    }

    [Fact]
    public async Task RunOnce_IssuePressed_IssuesWhatWasShownOnce()
    {
        ShownDraft shown = Draft("AT1_P1");
        _billing.Answer = new DraftList([], [], [shown], []);
        _billing.Issuing = new IssuedList([new Phrase(FixedWords.IssuedLine, "AT1_P1", "2026-12-001", 2800000m, new DateOnly(2026, 12, 15))], null, [Printed("2026-12-001")]);
        _llm.Answers(null, "show_drafts");
        _telegram.Deliver(FromOwner(1, "what is waiting?"), Pressed(2, "issue:1"), Pressed(3, "issue:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        (IReadOnlyList<ShownDraft> drafts, DateOnly issuedOn) = Assert.Single(_billing.Issued);
        Assert.Same(shown, Assert.Single(drafts));
        Assert.Equal(Today, issuedOn);
        Assert.Equal("Issued 1 invoice(s):\n- AT1_P1: invoice 2026-12-001, 2,800,000, due on 12/15/2026", _telegram.Sent[1].Text);
        Assert.Equal(FixedWords.DraftsOld, _telegram.Sent[2].Text);
        Assert.Equal(["Area 1", "Room AT1_P1, invoice 2026-12-001", "Issued on 12/10/2026, due on 12/15/2026", "Rent: 2,800,000", "Total: 2,800,000"],
            Assert.Single(_images.Saved).Lines);
        Assert.Equal(("2026-12-001", new SavedImage("2026-12-001.png", "2026-12", "/invoices/2026-12/2026-12-001.png")), Assert.Single(_billing.Images));
        Assert.Equal((OwnerId, "/invoices/2026-12/2026-12-001.png", "Room AT1_P1, invoice 2026-12-001"), Assert.Single(_telegram.Photos));
    }

    private static IssuedInvoice Printed(string number) => new IssuedInvoice(number, "Area 1",
    [
        new Phrase(FixedWords.ImageRoom, "AT1_P1", number), new Phrase(FixedWords.ImageDays, Today, new DateOnly(2026, 12, 15)),
        new Phrase(FixedWords.ItemPlain, "Rent", 2800000m), new Phrase(FixedWords.DraftTotal, 2800000m),
    ]);

    [Fact]
    public async Task RunOnce_AnImageFails_TheInvoiceStaysIssuedAndTheOwnerIsTold()
    {
        _images.Fails = true;
        _billing.Answer = new DraftList([], [], [Draft("AT1_P1")], []);
        _billing.Issuing = new IssuedList([new Phrase(FixedWords.IssuedLine, "AT1_P1", "2026-12-001", 2800000m, new DateOnly(2026, 12, 15))], null, [Printed("2026-12-001")]);
        _llm.Answers(null, "show_drafts");
        _telegram.Deliver(FromOwner(1, "show"), Pressed(2, "issue:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.StartsWith("Issued 1 invoice(s):", _telegram.Sent[1].Text, StringComparison.Ordinal);
        Assert.Equal("I could not make or send the image of invoice 2026-12-001. Ask me to send it again.", _telegram.Sent[2].Text);
        Assert.Empty(_billing.Images);
        Assert.Empty(_telegram.Photos);
    }

    [Theory]
    [InlineData("2026-12-001", true)]
    [InlineData("2026-12-009", false)]
    public async Task RunOnce_TheOwnerAsksForAnInvoiceAgain_ItsImageAloneOrNoSuchInvoice(string asked, bool found)
    {
        _billing.Invoices.Add(Printed("2026-12-001"));
        _llm.Answers(null, "send_invoice", input: $$"""{"invoice":"{{asked}}"}""");
        _telegram.Deliver(FromOwner(1, "send me the invoice " + asked));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(found ? [] : [$"There is no issued invoice {asked}."], _telegram.Sent.Select(sent => sent.Text));
        Assert.Equal(found ? ["/invoices/2026-12/2026-12-001.png"] : [], _telegram.Photos.Select(photo => photo.Path));
        Assert.Equal(found ? 1 : 0, _billing.Images.Count);
    }

    [Fact]
    public async Task RunOnce_ADraftChangedSinceItWasShown_ShownAgainUnderANewButton()
    {
        _billing.Answer = new DraftList([], [], [Draft("AT1_P1")], []);
        _billing.Issuing = new IssuedList([], new DraftList([], [], [Draft("AT1_P1", "b")], []), []);
        _llm.Answers(null, "show_drafts");
        _telegram.Deliver(FromOwner(1, "show the invoices"), Pressed(2, "issue:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.StartsWith(FixedWords.DraftsChanged + "\nAT1_P1, invoice for 12/2026", _telegram.Sent[1].Text, StringComparison.Ordinal);
        Assert.Equal(("Issue", "issue:2"), _telegram.Buttons[1]);
    }

    [Fact]
    public async Task RunOnce_AnIssueButtonAfterANewerOne_IssuesNothing()
    {
        _billing.Answer = new DraftList([], [], [Draft("AT1_P1")], []);
        _llm.Answers(null, "show_drafts");
        _llm.Answers(null, "show_drafts");
        _telegram.Deliver(FromOwner(1, "show"), FromOwner(2, "show again"), Pressed(3, "issue:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(FixedWords.DraftsOld, _telegram.Sent[2].Text);
        Assert.Empty(_billing.Issued);
    }

    private static PaymentPlan Plan(params Phrase[] problems) => new PaymentPlan(
        problems,
        [new Phrase(FixedWords.PaymentHeader, "AT1_P3", 2000000m, Today), new Phrase(FixedWords.PaymentPart, "2026-11-003", 1000000m, 0m),
            new Phrase(FixedWords.PaymentPart, "2026-12-003", 1000000m, 1800000m)],
        "AT1_P3", Today, [new PaymentPart("2026-11-003", 1000000m, 1000000m), new PaymentPart("2026-12-003", 1000000m, 2800000m)], null);

    [Fact]
    public async Task RunOnce_APaymentReadBack_RecordedOnceAtTheButton()
    {
        _billing.Plan = Plan();
        _llm.Answers(null, "record_payment", input: """{"room":"AT1_P3","amount":"2000000","paid_on":"2026-12-09"}""");
        _telegram.Deliver(FromOwner(1, "P3 paid 2 million on the 9th"), Pressed(2, "pay:1"), Pressed(3, "pay:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal((new GivenPayment("AT1_P3", "2000000"), new DateOnly(2026, 12, 9)), Assert.Single(_billing.Planned));
        Assert.Equal(
            "AT1_P3 paid 2,000,000 on 12/10/2026:\n- Invoice 2026-11-003: 1,000,000; balance after it: 0\n"
            + "- Invoice 2026-12-003: 1,000,000; balance after it: 1,800,000\nPress Record to record it.",
            _telegram.Sent[0].Text);
        Assert.Equal(("Record", "pay:1"), _telegram.Buttons[0]);
        Assert.Same(_billing.Plan, Assert.Single(_billing.Paid));
        Assert.Equal("Recorded.\n- Invoice 2026-11-003: 1,000,000; balance after it: 0\n- Invoice 2026-12-003: 1,000,000; balance after it: 1,800,000",
            _telegram.Sent[1].Text);
        Assert.Equal(FixedWords.PaymentOld, _telegram.Sent[2].Text);
    }

    [Fact]
    public async Task RunOnce_APaymentWithARestToName_AskedWithoutAButtonThenTheTypeNamed()
    {
        _billing.Plan = Plan(new Phrase(FixedWords.PaymentRestAsk, "AT1_P3", 200000m, "RENT (Rent)"));
        _llm.Answers(null, "record_payment", input: """{"room":"AT1_P3","amount":"4000000"}""");
        _llm.Answers(null, "put_rest_as", input: """{"charge_type":"RENT"}""");
        _llm.Answers(null, "put_rest_as", input: """{"charge_type":"RENT"}""");
        _telegram.Deliver(FromOwner(1, "P3 paid 4 million"));
        HousingBot bot = Start();

        await bot.RunOnceAsync(CancellationToken.None);
        _billing.Plan = Plan();
        _telegram.Deliver(FromOwner(2, "take it off the rent"), FromOwner(3, "the rent"));
        await bot.RunOnceAsync(CancellationToken.None);

        Assert.EndsWith("AT1_P3 gets 200,000 more than its invoices. Tell me which charge type to put it on the tab as: RENT (Rent).", _telegram.Sent[0].Text, StringComparison.Ordinal);
        Assert.False(_telegram.Buttons.ContainsKey(0));
        Assert.Equal(
            [(new GivenPayment("AT1_P3", "4000000"), Today), (new GivenPayment("AT1_P3", "4000000", "RENT"), Today)],
            _billing.Planned);
        Assert.Contains("App: asked which charge type the rest of the payment goes on the tab as", _llm.Asked[1].Message, StringComparison.Ordinal);
        Assert.Equal(("Record", "pay:1"), _telegram.Buttons[1]);
        // once it is planned without a question, a type named again is too late
        Assert.Equal(FixedWords.PaymentOld, _telegram.Sent[^1].Text);
    }

    [Fact]
    public async Task RunOnce_ARecordButtonAfterANewerOne_RecordsNothing()
    {
        _billing.Plan = Plan();
        _billing.Answer = new DraftList([], [], [Draft("AT1_P1")], []);
        _llm.Answers(null, "record_payment", input: """{"room":"AT1_P3","amount":"2000000"}""");
        _llm.Answers(null, "show_drafts");
        _telegram.Deliver(FromOwner(1, "P3 paid 2 million"), FromOwner(2, "show"), Pressed(3, "pay:1"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal(FixedWords.PaymentOld, _telegram.Sent[2].Text);
        Assert.Empty(_billing.Paid);
    }

    [Theory]
    [InlineData("""{"late_only":true}""", true)]
    [InlineData("""{"late_only":false}""", false)]
    [InlineData("""{}""", false)]
    public async Task RunOnce_WhoOwesWhat_TheListOrOnlyTheLate(string input, bool lateOnly)
    {
        _billing.Unpaid.AddRange([new Phrase(FixedWords.LateLine, "AT1_P3", "2026-11-003", 1000000m, 34), new Phrase(FixedWords.UnpaidTotal, 1000000m)]);
        _llm.Answers(null, "show_unpaid", input: input);
        _telegram.Deliver(FromOwner(1, "who is late?"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal([lateOnly], _billing.AskedUnpaid);
        Assert.Equal("- AT1_P3: invoice 2026-11-003, 1,000,000 owed, 34 day(s) late\n- Owed in all: 1,000,000", Assert.Single(_telegram.Sent).Text);
    }

    [Fact]
    public async Task RunOnce_ACollectionDay_TheBotWritesFirstOnceADayFromEightOClock()
    {
        _billing.Reminders.Add(new Phrase(FixedWords.CollectionDay, "AT1", "AT1_P1, AT1_P2"));
        HousingBot bot = Start();
        _clock.Now = new DateTimeOffset(2026, 12, 5, 7, 59, 0, TimeSpan.Zero);
        await bot.RunOnceAsync(CancellationToken.None);
        Assert.Empty(_telegram.Sent);

        _clock.Now = new DateTimeOffset(2026, 12, 5, 8, 0, 0, TimeSpan.Zero);
        await bot.RunOnceAsync(CancellationToken.None);
        await bot.RunOnceAsync(CancellationToken.None);
        _clock.Now = new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
        await bot.RunOnceAsync(CancellationToken.None);

        Assert.Equal(
            ["Today is collection day in AT1. Send me the meter readings of AT1_P1, AT1_P2.", "Today is collection day in AT1. Send me the meter readings of AT1_P1, AT1_P2."],
            _telegram.Sent.Select(sent => sent.Text));
        Assert.Equal([new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 6)], _billing.AskedOn);
    }
}
