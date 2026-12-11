using System.Text.Json;

namespace TelegramApp.Infrastructure.Tests;

public class TelegramClientTests
{
    private const string Token = "123:fake";

    private static FakeServer Telegram(string result) => new FakeServer($$"""{"ok":true,"result":{{result}}}""");

    [Fact]
    public async Task Receive_MessagesOfEveryKind_OnlyWhatTheBotNeeds()
    {
        using FakeServer server = Telegram("""
            [
              {"update_id":10,"message":{"message_id":1,"date":0,"from":{"id":1001,"is_bot":false,"first_name":"A","language_code":"fr"},"chat":{"id":1001,"type":"private"},"text":"/status"}},
              {"update_id":11,"message":{"message_id":2,"date":0,"from":{"id":1001,"is_bot":false,"first_name":"A"},"chat":{"id":-5,"type":"group","title":"G"},"text":"hi"}},
              {"update_id":12,"message":{"message_id":3,"date":0,"from":{"id":1001,"is_bot":false,"first_name":"A"},"chat":{"id":1001,"type":"private"},"sticker":{"file_id":"a","file_unique_id":"b","type":"regular","width":1,"height":1,"is_animated":false,"is_video":false}}},
              {"update_id":13}
            ]
            """);
        using HttpClient http = new HttpClient(server);

        IReadOnlyList<IncomingMessage> messages = await new TelegramClient(Token, http).ReceiveAsync(null, CancellationToken.None);

        Assert.Equal(
            [
                new IncomingMessage(10, 1001, IsPrivate: true, "/status", "fr"),
                new IncomingMessage(11, 1001, IsPrivate: false, "hi", null),
                new IncomingMessage(12, 1001, IsPrivate: true, null, null),
                new IncomingMessage(13, 0, IsPrivate: false, null, null),
            ],
            messages);
        Assert.False(Assert.Single(server.Calls).Body.TryGetProperty("offset", out _));
    }

    [Fact]
    public async Task Receive_AfterAnUpdate_AsksForTheNextOne()
    {
        using FakeServer server = Telegram("[]");
        using HttpClient http = new HttpClient(server);

        Assert.Empty(await new TelegramClient(Token, http).ReceiveAsync(13, CancellationToken.None));

        Assert.Equal(14, Assert.Single(server.Calls).Body.GetProperty("offset").GetInt32());
    }

    [Fact]
    public async Task Send_AText_GoesToTheUsersChatAsPlainText()
    {
        using FakeServer server = Telegram("""{"message_id":1,"date":0,"chat":{"id":1001,"type":"private"},"text":"x"}""");
        using HttpClient http = new HttpClient(server);

        await new TelegramClient(Token, http).SendAsync(1001, "AT1_P1 *owes*", CancellationToken.None);

        (string path, JsonElement body) = Assert.Single(server.Calls);
        Assert.EndsWith("/sendMessage", path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((1001L, "AT1_P1 *owes*"), (body.GetProperty("chat_id").GetInt64(), body.GetProperty("text").GetString()));
        Assert.False(body.TryGetProperty("parse_mode", out _));
    }

    [Fact]
    public async Task Send_ALongText_InPartsTelegramTakes()
    {
        using FakeServer server = Telegram("""{"message_id":1,"date":0,"chat":{"id":1001,"type":"private"},"text":"x"}""");
        using HttpClient http = new HttpClient(server);

        await new TelegramClient(Token, http).SendAsync(1001, new string('a', 4096) + "b", CancellationToken.None);

        Assert.Equal([4096, 1], server.Calls.Select(call => call.Body.GetProperty("text").GetString()!.Length));
    }

    [Fact]
    public async Task Send_ALongTextWithAnEmojiAtTheCut_KeepsItWhole()
    {
        using FakeServer server = Telegram("""{"message_id":1,"date":0,"chat":{"id":1001,"type":"private"},"text":"x"}""");
        using HttpClient http = new HttpClient(server);

        await new TelegramClient(Token, http).SendAsync(1001, new string('a', 4095) + "\U0001F600b", CancellationToken.None);

        Assert.Equal([new string('a', 4095), "\U0001F600b"], server.Calls.Select(call => call.Body.GetProperty("text").GetString()));
    }
}
