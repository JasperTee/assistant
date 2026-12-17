namespace Assistant.Domain.Scheduling;

/// <summary>The same intended instant has one identity regardless of its displayed offset.</summary>
public readonly record struct Occurrence(Guid ScheduleId, DateTimeOffset DueAt);
