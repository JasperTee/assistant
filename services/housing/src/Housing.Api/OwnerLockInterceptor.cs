using Grpc.Core.Interceptors;
using Housing.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore.Storage;

namespace Housing.Api;

/// <summary>
/// Runs each call of an owner in its own transaction, after the owner's earlier calls (ADR-50): see <see cref="OwnerLock"/>.
/// A call without an owner (AddOwner, or a missing header the call refuses itself) runs as it is.
/// </summary>
/// <param name="ownerLock">The call's owner lock.</param>
public sealed class OwnerLockInterceptor(OwnerLock ownerLock) : Interceptor
{
    /// <inheritdoc/>
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(continuation);
        if (!Guid.TryParse(context.RequestHeaders.GetValue(OwnerHeader.Name), out Guid ownerId))
        {
            return await continuation(request, context);
        }

        await using IDbContextTransaction transaction = await ownerLock.TakeAsync(ownerId, context.CancellationToken);
        TResponse response = await continuation(request, context);
        await transaction.CommitAsync(context.CancellationToken);
        return response;
    }
}
