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

    [Theory]
    [InlineData("""{"ok":true,"result":true}""")]
    [InlineData("""{"ok":false,"error_code":400,"description":"Bad Request: query is too old"}""")]
    public async Task Receive_AButtonPressed_ComesWithWhatItBringsBackAndStopsWaiting(string answered)
    {
        using FakeServer server = Telegram("""
            [
              {"update_id":14,"callback_query":{"id":"77","from":{"id":1001,"is_bot":false,"first_name":"A","language_code":"vi"},"chat_instance":"c","data":"save:1",
                "message":{"message_id":5,"date":0,"chat":{"id":1001,"type":"private"},"text":"list"}}}
            ]
            """);
        server.Answers["answerCallbackQuery"] = answered;
        using HttpClient http = new HttpClient(server);

        IReadOnlyList<IncomingMessage> messages = await new TelegramClient(Token, http).ReceiveAsync(null, CancellationToken.None);

        Assert.Equal([new IncomingMessage(14, 1001, IsPrivate: true, null, "vi", "save:1")], messages);
        Assert.Contains("callback_query", server.Calls[0].Body.GetProperty("allowed_updates").EnumerateArray().Select(kind => kind.GetString()));
        Assert.Equal("77", server.Calls[1].Body.GetProperty("callback_query_id").GetString());
    }

    [Fact]
    public async Task Send_WithAButton_UnderTheLastPart()
    {
        using FakeServer server = Telegram("""{"message_id":1,"date":0,"chat":{"id":1001,"type":"private"},"text":"x"}""");
        using HttpClient http = new HttpClient(server);

        await new TelegramClient(Token, http).SendAsync(1001, new string('a', 4096) + "b", "Save", "save:3", CancellationToken.None);

        Assert.False(server.Calls[0].Body.TryGetProperty("reply_markup", out _));
        JsonElement button = server.Calls[1].Body.GetProperty("reply_markup").GetProperty("inline_keyboard")[0][0];
        Assert.Equal(("Save", "save:3"), (button.GetProperty("text").GetString(), button.GetProperty("callback_data").GetString()));
    }

    [Fact]
    public async Task SendPhoto_AFileOnDisk_SentAsAFormWithItsCaption()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.CreateVersion7()}.png");
        await File.WriteAllBytesAsync(path, [137, 80, 78, 71]);
        using FakeServer server = Telegram("""{"message_id":1,"date":0,"chat":{"id":1001,"type":"private"},"photo":[]}""");
        using HttpClient http = new HttpClient(server);

        try
        {
            await new TelegramClient(Token, http).SendPhotoAsync(1001, path, "Room AT1_P1, invoice 2026-12-001", CancellationToken.None);
        }
        finally
        {
            File.Delete(path);
        }

        (string called, JsonElement form) = Assert.Single(server.Calls);
        Assert.EndsWith("/sendPhoto", called, StringComparison.Ordinal);
        Assert.Contains("Room AT1_P1, invoice 2026-12-001", form.GetString(), StringComparison.Ordinal);
        Assert.Contains(Path.GetFileName(path), form.GetString(), StringComparison.Ordinal);
    }
}
