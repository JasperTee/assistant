namespace Housing.Api;

/// <summary>
/// Who is calling (ADR-46): the app puts the owner's id in the "owner-id" header of every call but AddOwner, as large services carry the
/// signed-in user, so the LLM that fills a call's message never sees or picks an owner. The service trusts the header because only the
/// app can reach it, inside the Docker network.
/// </summary>
public static class OwnerHeader
{
    /// <summary>The header's name.</summary>
    public const string Name = "owner-id";

    /// <summary>The owner the call is for.</summary>
    /// <param name="context">The call.</param>
    /// <returns>The owner's id.</returns>
    /// <exception cref="RpcException">UNAUTHENTICATED: the header is missing or not an id.</exception>
    public static Guid OwnerId(this ServerCallContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Guid.TryParse(context.RequestHeaders.GetValue(Name), out Guid ownerId)
            ? ownerId
            : throw new RpcException(new Status(StatusCode.Unauthenticated, $"Every call but AddOwner carries the owner's id in the \"{Name}\" header."));
    }
}
