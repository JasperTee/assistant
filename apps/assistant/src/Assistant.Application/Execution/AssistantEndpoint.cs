using Assistant.Application.UseCases;
using Assistant.Application.UseCases.Housing;

namespace Assistant.Application.Execution;

/// <summary>Maps the existing channel-neutral envelopes to typed application entry points.</summary>
public sealed class AssistantEndpoint(IUseCase<GetInvoice.Query> invoices, IUseCase<IncomingMessage.Text> conversations)
    : IAssistant
{
    public Task<OutgoingMessage> HandleAsync(IncomingMessage message, RequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return message switch
        {
            IncomingMessage.Command { Operation: GetInvoice.Operation, Version: GetInvoice.Version } command =>
                invoices.ExecuteAsync(new GetInvoice.Query(command.EventId, command.ConversationId, command.ReceivedAt, command.Key),
                    request, cancellationToken),
            IncomingMessage.Command => Task.FromResult<OutgoingMessage>(new OutgoingMessage.Failed(OutgoingMessage.Failure.Denied)),
            IncomingMessage.Text text => conversations.ExecuteAsync(text, request, cancellationToken),
            _ => Task.FromResult<OutgoingMessage>(new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidInput)),
        };
    }
}
