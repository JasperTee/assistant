using Assistant.Application.Ports;

namespace Assistant.Application.Context;

public sealed class ContextBuilder(IContextReader reader, TimeProvider clock, int inputLimit, int outputReserve, int safetyMargin)
{
    internal sealed record Selection(AgentContext Context, ContextScope Audience, IReadOnlyList<ContextCandidate> Sources)
    {
        internal void RequireCurrent(DateTimeOffset now)
        {
            if (Sources.Any(item => item.Source.Resolve(Audience, now) != item.Revision))
            {
                throw new AssistantException(AssistantError.ContextUnavailable);
            }
        }
    }

    internal async Task<Selection> BuildAsync(IncomingMessage.Text message, RequestContext request, ContextScope audience,
        IAgent agent, IReadOnlyList<ToolDefinition> allowed, CancellationToken cancellationToken)
    {
        IReadOnlyList<AgentContext.Tool> tools = Array.AsReadOnly(allowed.Select(tool =>
            new AgentContext.Tool(tool.Contract.Policy.Operation, tool.Contract.Policy.Version, tool.Contract.InputSchema)).ToArray());
        request.CheckTime(clock, cancellationToken);
        IContextReader.Input input = await reader.ListCandidatesAsync(message, audience, tools, cancellationToken);
        if (string.IsNullOrWhiteSpace(input.Text) || input.FixedTokens <= 0)
        {
            throw new AssistantException(AssistantError.ContextUnavailable);
        }

        ContextBudget budget = new ContextBudget(checked((int)agent.Limit.Tokens), inputLimit, outputReserve, safetyMargin, input.FixedTokens);
        ContextCandidate[] candidates = input.Candidates.ToArray();
        IReadOnlyList<ContextReference> selected = budget.Select(audience, clock.GetUtcNow(), candidates);
        Dictionary<ContextReference, ContextCandidate> byRevision = [];
        foreach (ContextCandidate candidate in candidates)
        {
            // A stale optional source must never stand in for a required source with the same reference.
            if (!byRevision.TryAdd(candidate.Revision, candidate))
            {
                throw new AssistantException(AssistantError.InvalidContext);
            }
        }

        List<string> evidence = [];
        List<ContextCandidate> included = [];
        foreach (ContextReference revision in selected)
        {
            request.CheckTime(clock, cancellationToken);
            ContextCandidate item = byRevision[revision];
            IContextReader.Projection? projection = null;
            if (item.Source.Resolve(audience, clock.GetUtcNow()) == revision)
            {
                request.CheckTime(clock, cancellationToken);
                projection = await reader.ReadRevisionAsync(revision, audience, cancellationToken);
            }

            if (projection is null || projection.Revision != revision || string.IsNullOrWhiteSpace(projection.Text)
                || item.Source.Resolve(audience, clock.GetUtcNow()) != revision)
            {
                if (item.Required)
                {
                    throw new AssistantException(AssistantError.ContextUnavailable);
                }

                continue;
            }

            included.Add(item);
            evidence.Add(projection.Text);
        }

        AgentContext context = new AgentContext(audience.Role, input.Text, evidence.AsReadOnly(), tools);
        return new Selection(context, audience, included.AsReadOnly());
    }
}
