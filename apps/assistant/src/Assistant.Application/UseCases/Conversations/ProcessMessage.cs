using Assistant.Application.UseCases.Housing;

namespace Assistant.Application.UseCases.Conversations;

/// <summary>Interprets a message and routes an allowed proposal within its original request.</summary>
public sealed class ProcessMessage(GetInvoice invoices, Orchestrator orchestrator)
    : UseCase<IncomingMessage.Text>(invoices.Executor)
{
    private protected override Task<OutgoingMessage> RunAsync(IncomingMessage.Text message, RequestContext request,
        RequestContext.Access access, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message.Content))
        {
            return Task.FromResult<OutgoingMessage>(new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidInput));
        }

        return orchestrator.InterpretAsync(message, request, access, Executor, DispatchAsync, cancellationToken);
    }

    private Task<OutgoingMessage> DispatchAsync(Orchestrator.Proposal proposal, CancellationToken cancellationToken) =>
        proposal.Call switch
        {
            { Operation: GetInvoice.Operation, Version: GetInvoice.Version } =>
                invoices.ReadAsync(proposal.Scope, proposal.Tool, proposal.Call, proposal.Remaining, proposal.Inputs, cancellationToken),
            _ => throw new AssistantException(AssistantError.AccessDenied),
        };
}
