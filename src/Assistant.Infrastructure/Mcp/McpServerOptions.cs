using System.Collections.Frozen;

namespace Assistant.Infrastructure.Mcp;

/// <summary>One trusted server and the tools approved on it. The host supplies an authenticated client bound to the current scope with redirects disabled.</summary>
public sealed class McpServerOptions
{
    public McpServerOptions(string name, Uri endpoint, HttpClient client,
        IReadOnlyDictionary<string, RiskLevel> tools, TimeSpan? timeout = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(tools);
        if (!endpoint.IsAbsoluteUri || (endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback))
            || endpoint.UserInfo.Length > 0 || endpoint.Fragment.Length > 0)
        {
            throw new ArgumentException("Use an absolute HTTPS endpoint or local HTTP endpoint.", nameof(endpoint));
        }

        if (tools.Any(tool => string.IsNullOrWhiteSpace(tool.Key)
            || tool.Value is not (RiskLevel.Read or RiskLevel.WriteSelf or RiskLevel.External)))
        {
            throw new ArgumentException("Each approved tool needs a name and a permitted risk level.", nameof(tools));
        }

        Name = name;
        Endpoint = endpoint;
        Client = client;
        Tools = tools.ToFrozenDictionary(StringComparer.Ordinal);
        Timeout = timeout ?? TimeSpan.FromSeconds(30);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(Timeout, TimeSpan.Zero);
    }

    public string Name { get; }
    public Uri Endpoint { get; }
    public TimeSpan Timeout { get; }

    /// <summary>The approved tools by the name the server gives them. Nothing else is published.</summary>
    public IReadOnlyDictionary<string, RiskLevel> Tools { get; }
    internal HttpClient Client { get; }
}
