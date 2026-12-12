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
    private readonly FakeLlm _llm = new FakeLlm();
    private readonly FakeSpending _spending = new FakeSpending();
    private readonly FakeTranslations _translations = new FakeTranslations();
    private readonly FakeClock _clock = new FakeClock();

    // a new bot over the same Telegram and database, as after a restart; the LLM may cost 10 a month
    private HousingBot Start()
    {
        LimitedLlm llm = new LimitedLlm(_llm, _spending, 10m, _clock);
        Words words = new Words(_translations, llm, _clock, NullLogger<Words>.Instance);
        return new HousingBot(_telegram, _handled, _housing, _workbook, _owners, llm, words, new ShortMemory(_clock), OwnerId, NullLogger<HousingBot>.Instance);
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
}
