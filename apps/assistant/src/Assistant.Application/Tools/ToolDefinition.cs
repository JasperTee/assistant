using System.Text.RegularExpressions;

namespace Assistant.Application.Tools;

/// <summary>Trusted registration. Discovery can report a compatible schema but cannot supply executable behavior.</summary>
public sealed record ToolDefinition
{
    public sealed record Schema(string Service, ActionPolicy Policy, string InputSchema, string OutputSchema);

    // A lookup key is one complete token. Punctuation can separate multiple candidates.
    private static readonly Regex Tokens = new Regex(@"[\w-]+", RegexOptions.NonBacktracking);
    private readonly Regex _keys;
    private readonly Func<string, ToolResult, OutgoingMessage?> _project;

    private ToolDefinition(Schema contract, string keyPattern, Func<string, ToolResult, OutgoingMessage?> project)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPattern);
        if (contract.Policy is not { Risk: RiskLevel.Read, Version: > 0 }
            || string.IsNullOrWhiteSpace(contract.Policy.Operation) || string.IsNullOrWhiteSpace(contract.Service)
            || string.IsNullOrWhiteSpace(contract.InputSchema) || string.IsNullOrWhiteSpace(contract.OutputSchema))
        {
            throw new ArgumentException("Invalid read registration.", nameof(contract));
        }

        Contract = contract;
        _keys = new Regex(@"\A(?:" + keyPattern + @")\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        _project = project;
    }

    public Schema Contract { get; }

    private Func<OutgoingMessage.Failed, bool>? AllowDetails { get; init; }

    public static ToolDefinition Read<T>(Schema contract, string keyPattern, Func<string, T, bool> validate,
        Func<OutgoingMessage.Failed, bool>? allowDetails = null)
    {
        ArgumentNullException.ThrowIfNull(validate);
        return new ToolDefinition(contract, keyPattern, (key, result) =>
            result is ToolResult.Data<T> data && data.Value is not null && validate(key, data.Value)
                ? new OutgoingMessage.Data<T>(data.Value) : null)
        {
            AllowDetails = allowDetails,
        };
    }

    internal OutgoingMessage.Failed ProjectFailure(OutgoingMessage.Failed error)
    {
        // A known status alone does not authorize service-supplied details.
        return AllowDetails?.Invoke(error) == true ? error : new OutgoingMessage.Failed(error.Reason);
    }

    internal bool IsValidKey(string key) =>
        !string.IsNullOrWhiteSpace(key) && _keys.IsMatch(key);

    internal bool IsUnambiguous(string text, string key)
    {
        bool found = false;
        foreach (ValueMatch match in Tokens.EnumerateMatches(text.AsSpan()))
        {
            ReadOnlySpan<char> token = text.AsSpan(match.Index, match.Length);
            if (!_keys.IsMatch(token))
            {
                continue;
            }

            if (!token.SequenceEqual(key))
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    internal OutgoingMessage? Project(string key, ToolResult result) => _project(key, result);
}
