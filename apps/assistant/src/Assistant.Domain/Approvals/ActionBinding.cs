namespace Assistant.Domain.Approvals;

/// <summary>Use opaque references for the destination, canonical arguments and relevant record versions.</summary>
public sealed record ActionBinding(
    Guid OwnerId, Guid TaskId, Guid StepId, int PlanVersion, ActionPolicy Policy,
    string Destination, string ArgumentsDigest, string RecordVersion)
{
    public override string ToString() => nameof(ActionBinding);
}
