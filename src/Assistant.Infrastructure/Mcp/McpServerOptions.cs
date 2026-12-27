namespace Assistant.Infrastructure.Mcp;

/// <summary>One trusted server. The host supplies an authenticated client bound to the current scope with redirects disabled.</summary>
public sealed class McpServerOptions
{
    public McpServerOptions(string name, Uri endpoint, HttpClient client, TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(client);
        if (!endpoint.IsAbsoluteUri || (endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback))
            || endpoint.UserInfo.Length > 0 || endpoint.Fragment.Length > 0)
        {
            throw new ArgumentException("Use an absolute HTTPS endpoint or local HTTP endpoint.", nameof(endpoint));
        }

        Name = name;
        Endpoint = endpoint;
        Client = client;
        Timeout = timeout ?? TimeSpan.FromSeconds(30);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(Timeout, TimeSpan.Zero);
    }

    public string Name { get; }
    public Uri Endpoint { get; }
    public TimeSpan Timeout { get; }
    internal HttpClient Client { get; }
}
