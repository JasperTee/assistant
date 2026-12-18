namespace Assistant.Application.Execution;

public interface IAssistant
{
    Task<OutgoingMessage> HandleAsync(IncomingMessage message, RequestContext request, CancellationToken cancellationToken);
}
