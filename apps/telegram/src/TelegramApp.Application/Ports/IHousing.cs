namespace TelegramApp.Application.Ports;

/// <summary>The housing service, reached over gRPC (ADR-46).</summary>
public interface IHousing
{
    /// <summary>Ask whether the service and its database answer.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>True when both do.</returns>
    Task<bool> IsUpAsync(CancellationToken cancellationToken);
}
