namespace Assistant.Application.Execution;

/// <summary>Routes one authenticated read. The host binds the direct role and the allowed specialist set.</summary>
public sealed class Orchestrator : IAssistant
{
    private readonly ToolExecutor _executor;
    private readonly ContextBuilder _builder;
    private readonly AgentRole _direct;
    private readonly IAgent _supervisor;
    private readonly Dictionary<string, IAgent> _specialists;

    public Orchestrator(ToolExecutor executor, ContextBuilder builder, AgentRole direct, IAgent supervisor,
        IEnumerable<IAgent> specialists)
    {
        _executor = executor;
        _builder = builder;
        _direct = direct;
        _supervisor = supervisor;
        _specialists = specialists.ToDictionary(agent => agent.Role.Name, StringComparer.Ordinal);
        if (_specialists.ContainsKey(supervisor.Role.Name))
        {
            throw new ArgumentException("Roles must be distinct.", nameof(specialists));
        }
    }

    public async Task<OutgoingMessage> HandleAsync(IncomingMessage message, RequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        DateTimeOffset now = _executor.Clock.GetUtcNow();
        if (request.PrincipalId == Guid.Empty || request.TaskId == Guid.Empty || message.EventId == Guid.Empty
            || request.ConversationId == Guid.Empty || message.ConversationId != request.ConversationId
            || message.ReceivedAt > now || request.Delivery is null || string.IsNullOrWhiteSpace(request.Channel)
            || string.IsNullOrWhiteSpace(request.ChannelInstance))
        {
            return new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied);
        }

        if (request.Deadline <= now || (request.Deadline - now).TotalMilliseconds > uint.MaxValue - 1)
        {
            return new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached);
        }

        using CancellationTokenSource timeout = new CancellationTokenSource(request.Deadline - now, _executor.Clock);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            RequestContext.Access access = await _executor.RefreshAsync(request, null, linked.Token);
            return message switch
            {
                IncomingMessage.Command command => await DirectAsync(command, request, access, linked.Token),
                IncomingMessage.Text text when !string.IsNullOrWhiteSpace(text.Content) =>
                    await InterpretAsync(text, request, access, linked.Token),
                _ => new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidInput),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AssistantException error)
        {
            return new OutgoingMessage.Failed(error.Error switch
            {
                AssistantError.InsufficientBudget or AssistantError.AnalysisLimit or AssistantError.DeadlineReached =>
                    OutgoingMessage.Failure.LimitReached,
                _ => OutgoingMessage.Failure.Denied,
            });
        }
        catch (Exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new OutgoingMessage.Failed(timeout.IsCancellationRequested
                ? OutgoingMessage.Failure.LimitReached : OutgoingMessage.Failure.Unavailable);
        }
    }

    private async Task<OutgoingMessage> DirectAsync(IncomingMessage.Command command, RequestContext request,
        RequestContext.Access access, CancellationToken cancellationToken)
    {
        ToolExecutor.Scope scope = new ToolExecutor.Scope(request, access, _direct, request.Delivery, true);
        ToolCall proposal = new ToolCall(command.Operation, command.Version, command.Key?.Trim() ?? string.Empty);
        ToolDefinition tool = ToolRegistry.Resolve(await _executor.ListAsync(scope, access, cancellationToken), proposal);
        if (!tool.IsValidKey(proposal.Key))
        {
            return new OutgoingMessage.Clarification("key");
        }

        return await _executor.ExecuteAsync(scope, tool, proposal, request.Capacity, [], cancellationToken);
    }

    private async Task<OutgoingMessage> InterpretAsync(IncomingMessage.Text message, RequestContext request,
        RequestContext.Access access, CancellationToken cancellationToken)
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
            IReadOnlyList<ToolDefinition> allowed = await _executor.ListAsync(scope, access, cancellationToken);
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
                RequestContext.Access current = await _executor.RefreshAsync(request, access, token);
                if (allowed.Any(tool => !ToolRegistry.IsPermitted(scope, current, tool)))
                {
                    throw new AssistantException(AssistantError.AccessDenied);
                }

                foreach (ContextBuilder.Selection input in inputs)
                {
                    input.RequireCurrent(_executor.Clock.GetUtcNow());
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
                    access = await _executor.RefreshAsync(request, access, cancellationToken);
                    agent = specialist;
                    break;
                case AgentReply.Propose { Call: { } proposal }:
                    ToolDefinition tool = ToolRegistry.Resolve(allowed, proposal);
                    if (!tool.IsValidKey(proposal.Key) || !tool.IsUnambiguous(message.Content, proposal.Key)
                        || !tool.IsUnambiguous(selection.Context.Request, proposal.Key))
                    {
                        return new OutgoingMessage.Clarification("key");
                    }

                    return await _executor.ExecuteAsync(scope, tool, proposal, remaining, inputs, cancellationToken);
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
