namespace Assistant.Domain.Context;

/// <summary>Provenance of an opaque reference. No kind conveys execution authority.</summary>
public enum ContextKind
{
    OwnerTurn = 1,
    AssistantTurn,
    OperationName,
    Preference,
    Decision,
    ProjectNote,
}
