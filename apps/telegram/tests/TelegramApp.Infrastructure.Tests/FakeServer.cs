using System.Net;
using System.Text;
using System.Text.Json;

namespace TelegramApp.Infrastructure.Tests;

/// <summary>The other side of an HTTP client: remembers each call and always gives the same answer.</summary>
/// <param name="answer">The answer, as JSON.</param>
internal sealed class FakeServer(string answer) : HttpMessageHandler
{
    public List<(string Path, JsonElement Body)> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null ? "{}" : await request.Content.ReadAsStringAsync(cancellationToken);
        Calls.Add((request.RequestUri!.AbsolutePath, JsonElement.Parse(body)));
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
    }
}
