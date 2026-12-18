using Assistant.Application.Ports;

namespace Assistant.Application.Tools;

public sealed class ToolExecutor(ToolRegistry registry, IAccessResolver resolver, TimeProvider clock)
{
    internal TimeProvider Clock => clock;

    internal sealed record Scope(RequestContext Request, RequestContext.Access Original, AgentRole Role,
        ContextScope Audience, bool Direct);

    internal async Task<RequestContext.Access> RefreshAsync(RequestContext request, RequestContext.Access? original,
        CancellationToken cancellationToken)
    {
        CheckTime(request, cancellationToken);
        RequestContext.Access? access = await resolver.ResolveAsync(request, cancellationToken);
        CheckTime(request, cancellationToken);
        request.Require(access, original);
        return access!;
    }

    internal async Task<IReadOnlyList<ToolDefinition>> ListAsync(Scope scope, RequestContext.Access access,
        CancellationToken cancellationToken)
    {
        CheckTime(scope.Request, cancellationToken);
        IReadOnlyList<ToolDefinition> available = await registry.AvailableAsync(scope, access, cancellationToken);
        CheckTime(scope.Request, cancellationToken);
        if (available.Count == 0)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        return available;
    }

    internal async Task<OutgoingMessage> ExecuteAsync(Scope scope, ToolDefinition tool, ToolCall proposal,
        ResourceUsage remaining, IReadOnlyList<ContextBuilder.Selection> inputs, CancellationToken cancellationToken)
    {
        RequestContext request = scope.Request;
        (ExecutionTask work, ActionBinding action) = PlanBuilder.Build(request, scope.Original, tool, proposal, remaining);
        // A model round trip can outlive the discovery snapshot. Direct reads just resolved it.
        if (!scope.Direct)
        {
            IReadOnlyList<ToolDefinition> current = await ListAsync(scope, scope.Original, cancellationToken);
            ToolRegistry.Resolve(current, proposal);
        }

        RequestContext.Access access = await RefreshAsync(request, scope.Original, cancellationToken);
        if (!ToolRegistry.IsPermitted(scope, access, tool))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        foreach (ContextBuilder.Selection input in inputs)
        {
            input.RequireCurrent(clock.GetUtcNow());
        }

        ResourceUsage reservation = new ResourceUsage(0, 1, 0);
        Attempt attempt = work.Start(action, access.Grants, reservation, clock.GetUtcNow());
        ToolResult result;
        try
        {
            result = await registry.Provider.InvokeAsync(tool.Contract, proposal, access.ServiceOwnerId, attempt, cancellationToken);
        }
        catch
        {
            work.Finish(attempt, AttemptOutcome.Uncertain, clock.GetUtcNow());
            throw;
        }

        OutgoingMessage response = ResponseComposer.Compose(tool, proposal.Key, access.ServiceOwnerId, attempt, result);
        work.Finish(attempt, response is OutgoingMessage.Failed ? AttemptOutcome.Failed : AttemptOutcome.Succeeded, clock.GetUtcNow());
        work.Settle(attempt.Id, reservation);
        RequestContext.Access final = await RefreshAsync(request, access, cancellationToken);
        if (!ToolRegistry.IsPermitted(scope, final, tool))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        return response;
    }

    private void CheckTime(RequestContext request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (clock.GetUtcNow() >= request.Deadline)
        {
            throw new AssistantException(AssistantError.DeadlineReached);
        }
    }
}
