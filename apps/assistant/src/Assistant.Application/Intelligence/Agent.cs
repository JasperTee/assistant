using Assistant.Application.Ports;

namespace Assistant.Application.Intelligence;

public abstract class Agent : IAgent
{
    private readonly IModelGateway _gateway;
    private readonly IUsageLedger _ledger;

    protected Agent(AgentRole role, string recipient, ResourceUsage limit, IModelGateway gateway, IUsageLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(role);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        if (limit.Calls != 1 || limit.Tokens is <= 0 or > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        Role = role;
        Recipient = recipient;
        Limit = limit;
        _gateway = gateway;
        _ledger = ledger;
    }

    public AgentRole Role { get; }
    public string Recipient { get; }
    public ResourceUsage Limit { get; }

    protected abstract bool Accepts(AgentReply reply);

    public async Task<ModelResult> ProposeAsync(AgentContext context, Guid ownerId, Guid taskId,
        Func<CancellationToken, Task> revalidate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(revalidate);
        cancellationToken.ThrowIfCancellationRequested();
        if (context.Role != Role.Name || ownerId == Guid.Empty || taskId == Guid.Empty)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        // Building context may have consumed the remaining time or invalidated access.
        await revalidate(cancellationToken);
        Guid id = Guid.CreateVersion7();
        if (!await _ledger.ReserveAsync(ownerId, taskId, id, Limit, cancellationToken))
        {
            throw new AssistantException(AssistantError.InsufficientBudget);
        }

        // Before dispatch a rejected request costs zero. After dispatch unknown usage must stay reserved.
        ResourceUsage? actual = default(ResourceUsage);
        try
        {
            await revalidate(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            actual = null;
            ModelResult result = await _gateway.GenerateAsync(context, Limit, cancellationToken);
            actual = result.Charge?.Measured(Limit);
            if (actual is null || result.Error is not null || result.Reply is null || !Accepts(result.Reply))
            {
                return new ModelResult(null, result.Charge, result.Error ?? ModelResult.Failure.InvalidResponse);
            }

            return result;
        }
        finally
        {
            // Accounting must survive request cancellation. Adapters enforce their own cleanup timeout.
            if (actual.HasValue)
            {
                await _ledger.SettleAsync(id, actual.Value, CancellationToken.None);
            }
            else
            {
                await _ledger.MarkUnknownAsync(id, CancellationToken.None);
            }
        }
    }
}
