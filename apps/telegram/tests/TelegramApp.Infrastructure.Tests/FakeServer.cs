using System.Net;
using System.Text;
using System.Text.Json;

namespace TelegramApp.Infrastructure.Tests;

/// <summary>The other side of an HTTP client: remembers each call and gives the same answer, or another one for a method named.</summary>
/// <param name="answer">The answer, as JSON.</param>
internal sealed class FakeServer(string answer) : HttpMessageHandler
{
    public List<(string Path, JsonElement Body)> Calls { get; } = [];

    /// <summary>Other answers, by the end of the path, such as "answerCallbackQuery".</summary>
    public Dictionary<string, string> Answers { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
        // a file goes as a form, not JSON: its text is kept as a JSON string
        Calls.Add((request.RequestUri!.AbsolutePath, body.StartsWith('{') ? JsonElement.Parse(body) : JsonSerializer.SerializeToElement(body)));
        string reply = Answers.FirstOrDefault(pair => request.RequestUri.AbsolutePath.EndsWith(pair.Key, StringComparison.OrdinalIgnoreCase)).Value ?? answer;
        return new HttpResponseMessage(reply.Contains("\"ok\":false", StringComparison.Ordinal) ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
        {
            Content = new StringContent(reply, Encoding.UTF8, "application/json"),
        };
    }
}
