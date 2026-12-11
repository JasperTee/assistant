using Grpc.Core;
using Grpc.Health.V1;

namespace TelegramApp.Infrastructure.Clients;

/// <summary>The housing service over gRPC.</summary>
/// <param name="channel">The channel to the service, inside the Docker network.</param>
public sealed class GrpcHousing(ChannelBase channel) : IHousing
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly Health.HealthClient _health = new Health.HealthClient(channel);

    /// <inheritdoc/>
    public async Task<bool> IsUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            HealthCheckResponse answer = await _health.CheckAsync(
                new HealthCheckRequest(), deadline: DateTime.UtcNow + Patience, cancellationToken: cancellationToken);
            return answer.Status == HealthCheckResponse.Types.ServingStatus.Serving;
        }
        catch (RpcException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
