namespace Assistant.Application.Ports;

/// <summary>Project allowed input only. Measure fixed tokens including instructions, request and tool schemas.</summary>
public interface IContextReader
{
    public sealed record Input(string Text, int FixedTokens, IReadOnlyList<ContextCandidate> Candidates)
    {
        public override string ToString() => nameof(Input);
    }

    public sealed record Projection(ContextReference Revision, string Text)
    {
        public override string ToString() => nameof(Projection);
    }

    Task<Input> ListCandidatesAsync(IncomingMessage.Text message, ContextScope audience,
        IReadOnlyList<AgentContext.Tool> tools, CancellationToken cancellationToken);

    Task<Projection?> ReadRevisionAsync(ContextReference revision, ContextScope audience, CancellationToken cancellationToken);
}
