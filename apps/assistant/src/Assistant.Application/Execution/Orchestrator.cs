namespace Assistant.Application.Execution;

/// <summary>Coordinates bounded interpretation and delegation for a conversation.</summary>
public sealed class Orchestrator
{
    private readonly ContextBuilder _builder;
    private readonly IAgent _supervisor;
    private readonly Dictionary<string, IAgent> _specialists;

    public Orchestrator(ContextBuilder builder, IAgent supervisor, IEnumerable<IAgent> specialists)
    {
        _builder = builder;
        _supervisor = supervisor;
        _specialists = specialists.ToDictionary(agent => agent.Role.Name, StringComparer.Ordinal);
        if (_specialists.ContainsKey(supervisor.Role.Name))
        {
            throw new ArgumentException("Roles must be distinct.", nameof(specialists));
        }
    }

    internal sealed record Proposal(ToolExecutor.Scope Scope, ToolDefinition Tool, ToolCall Call,
        ResourceUsage Remaining, IReadOnlyList<ContextBuilder.Selection> Inputs);

    internal async Task<OutgoingMessage> InterpretAsync(IncomingMessage.Text message, RequestContext request,
        RequestContext.Access access, ToolExecutor executor, Func<Proposal, CancellationToken, Task<OutgoingMessage>> dispatch,
        CancellationToken cancellationToken)
    {
        ResourceUsage remaining = request.Capacity;
        IAgent agent = _supervisor;
        List<ContextBuilder.Selection> inputs = [];
        IReadOnlyList<ToolDefinition>? parent = null;
        while (true)
        {
            RequireCapacity(remaining, agent.Limit);
            ContextScope audience = new ContextScope(access.Grants.OwnerId, agent.Role.Name, agent.Recipient, "plan");
            ToolExecutor.Scope scope = new ToolExecutor.Scope(request, access, agent.Role, audience, false);
            IReadOnlyList<ToolDefinition> allowed = await executor.ListAsync(scope, access, cancellationToken);
            if (parent is not null)
            {
                allowed = allowed.Intersect(parent).ToArray();
                if (allowed.Count == 0)
                {
                    throw new AssistantException(AssistantError.AccessDenied);
                }
            }

            ContextBuilder.Selection selection = await _builder.BuildAsync(message, request, audience, agent, allowed,
                cancellationToken);
            inputs.Add(selection);
            async Task RevalidateAsync(CancellationToken token)
            {
                RequestContext.Access current = await executor.RefreshAsync(request, access, token);
                if (allowed.Any(tool => !ToolRegistry.IsPermitted(scope, current, tool)))
                {
                    throw new AssistantException(AssistantError.AccessDenied);
                }

                foreach (ContextBuilder.Selection input in inputs)
                {
                    input.RequireCurrent(executor.Clock.GetUtcNow());
                }
            }

            ModelResult result = await agent.ProposeAsync(selection.Context, access.Grants.OwnerId, request.TaskId,
                RevalidateAsync, cancellationToken);
            await RevalidateAsync(cancellationToken);
            if (result.Error is not null || result.Charge?.Measured(agent.Limit) is not ResourceUsage cost)
            {
                return new OutgoingMessage.Failed(result.Error == ModelResult.Failure.Unavailable
                    ? OutgoingMessage.Failure.Unavailable : OutgoingMessage.Failure.InvalidResponse);
            }

            remaining = new ResourceUsage(remaining.Tokens - cost.Tokens, remaining.Calls - cost.Calls,
                remaining.CostUnits - cost.CostUnits);
            switch (result.Reply)
            {
                case AgentReply.Clarify:
                    return new OutgoingMessage.Clarification("key");
                case AgentReply.Assignment assignment when parent is null
                    && _specialists.TryGetValue(assignment.Role, out IAgent? specialist):
                    parent = allowed;
                    access = await executor.RefreshAsync(request, access, cancellationToken);
                    agent = specialist;
                    break;
                case AgentReply.Propose { Call: { } proposal }:
                    ToolDefinition tool = ToolRegistry.Resolve(allowed, proposal);
                    if (!tool.IsValidKey(proposal.Key) || !tool.IsUnambiguous(message.Content, proposal.Key)
                        || !tool.IsUnambiguous(selection.Context.Request, proposal.Key))
                    {
                        return new OutgoingMessage.Clarification("key");
                    }

                    return await dispatch(new Proposal(scope, tool, proposal, remaining, inputs), cancellationToken);
                default:
                    return new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied);
            }
        }
    }

    private static void RequireCapacity(ResourceUsage available, ResourceUsage limit)
    {
        if (limit.Calls != 1 || available.Calls < 1 || limit.Tokens > available.Tokens
            || limit.CostUnits > available.CostUnits)
        {
            throw new AssistantException(AssistantError.InsufficientBudget);
        }
    }
}
