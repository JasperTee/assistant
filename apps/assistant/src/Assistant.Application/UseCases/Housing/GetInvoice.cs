using Housing.Contracts.V1;

namespace Assistant.Application.UseCases.Housing;

/// <summary>Reads one numbered invoice under the authority and budget of the originating request.</summary>
public sealed class GetInvoice(ToolExecutor executor, AgentRole direct) : UseCase<GetInvoice.Query>(executor)
{
    public sealed record Query(Guid EventId, Guid ConversationId, DateTimeOffset ReceivedAt, string Number)
        : IncomingMessage(EventId, ConversationId, ReceivedAt);

    internal const string Operation = "invoice.get";
    internal const int Version = 1;

    private protected override async Task<OutgoingMessage> RunAsync(Query message, RequestContext request,
        RequestContext.Access access, CancellationToken cancellationToken)
    {
        ToolExecutor.Scope scope = new ToolExecutor.Scope(request, access, direct, request.Delivery, true);
        ToolCall call = new ToolCall(Operation, Version, message.Number?.Trim() ?? string.Empty);
        ToolDefinition tool = ToolRegistry.Resolve(await Executor.ListAsync(scope, access, cancellationToken), call);
        return await ReadAsync(scope, tool, call, request.Capacity, [], cancellationToken);
    }

    internal async Task<OutgoingMessage> ReadAsync(ToolExecutor.Scope scope, ToolDefinition tool, ToolCall call,
        ResourceUsage remaining, IReadOnlyList<ContextBuilder.Selection> inputs, CancellationToken cancellationToken)
    {
        if (call is not { Operation: Operation, Version: Version, Strategy: ExecutionStrategy.Direct })
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        if (!tool.IsValidKey(call.Key))
        {
            return new OutgoingMessage.Clarification("key");
        }

        OutgoingMessage response = await Executor.ExecuteAsync(scope, tool, call, remaining, inputs, cancellationToken);
        return response switch
        {
            OutgoingMessage.Data<Invoice> data when data.Value.Number == call.Key => data,
            OutgoingMessage.Failed failure => failure,
            _ => new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidResponse),
        };
    }
}
