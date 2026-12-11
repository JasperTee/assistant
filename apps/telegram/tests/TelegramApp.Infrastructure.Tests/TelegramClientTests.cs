using System.Net;
using System.Text;
using System.Text.Json;

namespace TelegramApp.Infrastructure.Tests;

public class TelegramClientTests
{
    private const string Token = "123:fake";

    // Telegram's side: remembers each call and answers with this result
    private sealed class Server(string result) : HttpMessageHandler
    {
        public List<(string Path, JsonElement Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request.RequestUri!.AbsolutePath, JsonDocument.Parse(body).RootElement));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"ok":true,"result":{{result}}}""", Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Receive_MessagesOfEveryKind_OnlyWhatTheBotNeeds()
    {
        using Server server = new Server("""
            [
              {"update_id":10,"message":{"message_id":1,"date":0,"from":{"id":1001,"is_bot":false,"first_name":"A"},"chat":{"id":1001,"type":"private"},"text":"/status"}},
              {"update_id":11,"message":{"message_id":2,"date":0,"from":{"id":1001,"is_bot":false,"first_name":"A"},"chat":{"id":-5,"type":"group","title":"G"},"text":"hi"}},
              {"update_id":12,"message":{"message_id":3,"date":0,"from":{"id":1001,"is_bot":false,"first_name":"A"},"chat":{"id":1001,"type":"private"},"sticker":{"file_id":"a","file_unique_id":"b","type":"regular","width":1,"height":1,"is_animated":false,"is_video":false}}},
              {"update_id":13}
            ]
            """);
        using HttpClient http = new HttpClient(server);

        IReadOnlyList<IncomingMessage> messages = await new TelegramClient(Token, http).ReceiveAsync(null, CancellationToken.None);

        Assert.Equal(
            [
                new IncomingMessage(10, 1001, IsPrivate: true, "/status"),
                new IncomingMessage(11, 1001, IsPrivate: false, "hi"),
                new IncomingMessage(12, 1001, IsPrivate: true, null),
                new IncomingMessage(13, 0, IsPrivate: false, null),
            ],
            messages);
        Assert.False(Assert.Single(server.Calls).Body.TryGetProperty("offset", out _));
    }

    [Fact]
    public async Task Receive_AfterAnUpdate_AsksForTheNextOne()
    {
        using Server server = new Server("[]");
        using HttpClient http = new HttpClient(server);

        Assert.Empty(await new TelegramClient(Token, http).ReceiveAsync(13, CancellationToken.None));

        Assert.Equal(14, Assert.Single(server.Calls).Body.GetProperty("offset").GetInt32());
    }

    [Fact]
    public async Task Send_AText_GoesToTheUsersChatAsPlainText()
    {
        using Server server = new Server("""{"message_id":1,"date":0,"chat":{"id":1001,"type":"private"},"text":"x"}""");
        using HttpClient http = new HttpClient(server);

        await new TelegramClient(Token, http).SendAsync(1001, "AT1_P1 *owes*", CancellationToken.None);

        (string path, JsonElement body) = Assert.Single(server.Calls);
        Assert.EndsWith("/sendMessage", path, StringComparison.OrdinalIgnoreCase);
        Assert.Equal((1001L, "AT1_P1 *owes*"), (body.GetProperty("chat_id").GetInt64(), body.GetProperty("text").GetString()));
        Assert.False(body.TryGetProperty("parse_mode", out _));
    }
}
