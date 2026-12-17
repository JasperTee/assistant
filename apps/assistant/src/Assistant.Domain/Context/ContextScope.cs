namespace Assistant.Domain.Context;

/// <summary>Exact audience and purpose for an owner-scoped fragment.</summary>
public sealed record ContextScope(Guid OwnerId, string Role, string Recipient, string Purpose)
{
    internal bool IsValid => OwnerId != Guid.Empty && !string.IsNullOrWhiteSpace(Role)
        && !string.IsNullOrWhiteSpace(Recipient) && !string.IsNullOrWhiteSpace(Purpose);

    public override string ToString() => nameof(ContextScope);
}
