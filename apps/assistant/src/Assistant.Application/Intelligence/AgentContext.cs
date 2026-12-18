namespace Assistant.Application.Intelligence;

/// <summary>Only this projection may reach the model. Authority and provider credentials stay with the host.</summary>
public sealed record AgentContext(string Role, string Request, IReadOnlyList<string> Evidence, IReadOnlyList<AgentContext.Tool> Tools)
{
    public sealed record Tool(string Operation, int Version, string InputSchema);

    public override string ToString() => nameof(AgentContext);
}
