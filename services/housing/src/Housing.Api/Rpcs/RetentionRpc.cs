using Housing.Api.Wire;

namespace Housing.Api.Rpcs;

/// <summary>Keeping data two years at most (tier 1, ADR-43).</summary>
/// <param name="retention">The retention workflow.</param>
public sealed class RetentionRpc(RetentionWorkflow retention) : Contracts.Retention.RetentionBase
{
    public override async Task<Contracts.PurgeResult> Purge(Contracts.PurgeRequest request, ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        Purge purge = await retention.PurgeAsync(context.OwnerId(), request.Today.Day("today"), context.CancellationToken);
        return purge.ToMessage();
    }
}
