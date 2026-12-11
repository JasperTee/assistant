using Microsoft.Extensions.Logging.Abstractions;

namespace TelegramApp.Application.Tests;

public class HousingBotTests
{
    private const long OwnerId = 1001;
    private const string NotUnderstood = "I do not understand that yet. Send /status to see whether everything is running.";

    private readonly FakeTelegram _telegram = new FakeTelegram();
    private readonly FakeHandledUpdates _handled = new FakeHandledUpdates();
    private readonly FakeHousing _housing = new FakeHousing();

    // a new bot over the same Telegram and database, as after a restart
    private HousingBot Start() =>
        new HousingBot(_telegram, _handled, _housing, OwnerId, NullLogger<HousingBot>.Instance);

    private static IncomingMessage FromOwner(long updateId, string? text) => new IncomingMessage(updateId, OwnerId, IsPrivate: true, text);

    [Theory]
    [InlineData("/start", "Hello. I look after your rented rooms. Send /status to see whether everything is running.")]
    [InlineData(" /status ", "Everything is running.")]
    [InlineData("hello", NotUnderstood)]
    [InlineData(null, NotUnderstood)]
    public async Task RunOnce_OwnersMessage_Answered(string? text, string expected)
    {
        _telegram.Deliver(FromOwner(1, text));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal([(OwnerId, expected)], _telegram.Sent);
    }

    [Fact]
    public async Task RunOnce_HousingDoesNotAnswer_SaysSo()
    {
        _housing.Up = false;
        _telegram.Deliver(FromOwner(1, "/status"));

        await Start().RunOnceAsync(CancellationToken.None);

        Assert.Equal("I am running, but the housing service does not answer.", Assert.Single(_telegram.Sent).Text);
    }

    [Fact]
    public async Task RunOnce_SomeoneElseOrAGroup_NoAnswer()
    {
        _telegram.Deliver(
            new IncomingMessage(1, 2002, IsPrivate: true, "/status"),
            new IncomingMessage(2, OwnerId, IsPrivate: false, "/status"),
            new IncomingMessage(3, 0, IsPrivate: false, "/status"));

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

        Assert.Equal("Everything is running.", _telegram.Sent[^1].Text);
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
}
