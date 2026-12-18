namespace Assistant.Application.Tools;

/// <summary>The initial read contract supports one lookup key. All proposal fields are untrusted.</summary>
public sealed record ToolCall(string Operation, int Version, string Key, ExecutionStrategy Strategy = ExecutionStrategy.Direct)
{
    public override string ToString() => nameof(ToolCall);
}
