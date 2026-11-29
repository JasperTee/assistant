namespace Housing.Domain.Exceptions;

/// <summary>One business rule: its number (the hundreds digit tells the kind, like HTTP status codes) and the rule in plain English (ADR-15).</summary>
/// <param name="Code">The rule's number, such as 102.</param>
/// <param name="Explanation">The rule itself, such as "A room can have only one lease in force at a time."</param>
public sealed record HousingError(int Code, string Explanation);
