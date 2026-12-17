namespace Assistant.Domain.Context;

/// <summary>Reference to a permitted projection. Content and provenance remain in their owning stores.</summary>
public sealed record ContextReference(Guid SourceId, Guid RevisionId, Guid ContentId, Guid EvidenceId, ContextKind Kind)
{
    public override string ToString() => nameof(ContextReference);
}
