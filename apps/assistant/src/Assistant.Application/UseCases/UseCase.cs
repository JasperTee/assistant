namespace Assistant.Application.UseCases;

/// <summary>Checks the authenticated envelope and bounds the full execution of one use case.</summary>
public abstract class UseCase<TMessage> : IUseCase<TMessage> where TMessage : IncomingMessage
{
    private protected UseCase(ToolExecutor executor) => Executor = executor;

    internal ToolExecutor Executor { get; }

    public async Task<OutgoingMessage> ExecuteAsync(TMessage message, RequestContext request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        DateTimeOffset now = Executor.Clock.GetUtcNow();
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

        using CancellationTokenSource timeout = new CancellationTokenSource(request.Deadline - now, Executor.Clock);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            RequestContext.Access access = await Executor.RefreshAsync(request, null, linked.Token);
            return await RunAsync(message, request, access, linked.Token);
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

    private protected abstract Task<OutgoingMessage> RunAsync(TMessage message, RequestContext request,
        RequestContext.Access access, CancellationToken cancellationToken);
}
