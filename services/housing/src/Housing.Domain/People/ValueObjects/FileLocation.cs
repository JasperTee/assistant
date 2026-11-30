namespace Housing.Domain.People.ValueObjects;

/// <summary>One place a copy of a file is kept (ADR-20).</summary>
/// <param name="Kind">The server, a backup or the cloud.</param>
/// <param name="Path">The path on the machine, or the URL.</param>
/// <param name="SavedAt">When the copy was saved.</param>
public sealed record FileLocation(LocationKind Kind, string Path, DateTimeOffset SavedAt);
