namespace Assistant.Application.UseCases;

/// <summary>Accepts one typed input and a separately authenticated request context.</summary>
public interface IUseCase<in TMessage> where TMessage : IncomingMessage
{
    Task<OutgoingMessage> ExecuteAsync(TMessage message, RequestContext request, CancellationToken cancellationToken);
}
