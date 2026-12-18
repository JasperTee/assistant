namespace Assistant.Application.Intelligence;

public abstract record AgentReply
{
    private AgentReply() { }

    public sealed record Clarify : AgentReply;
    public sealed record Propose(ToolCall Call) : AgentReply;
    public sealed record Assignment(string Role) : AgentReply;
}
