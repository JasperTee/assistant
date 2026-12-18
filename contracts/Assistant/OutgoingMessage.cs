namespace Assistant.Contracts;

/// <summary>Channel-neutral replies. Only a registered payload type can be returned by the orchestrator.</summary>
public abstract record OutgoingMessage
{
    private OutgoingMessage() { }

    public sealed record Data<T>(T Value) : OutgoingMessage;
    public sealed record Clarification(string Field) : OutgoingMessage;
    public sealed record Violation(int Code, string Subject);
    public sealed record Failed(Failure Reason, int? RuleCode = null,
        IReadOnlyList<Violation>? Violations = null) : OutgoingMessage
    {
        public IReadOnlyList<Violation>? Violations { get; } =
            Violations is null ? null : Array.AsReadOnly(Violations.ToArray());
    }

    public enum Failure
    {
        Denied,
        InvalidInput,
        InvalidResponse,
        Unavailable,
        LimitReached,
        NotFound,
        Refused,
        Conflict,
    }

    public sealed override string ToString() => nameof(OutgoingMessage);
}
