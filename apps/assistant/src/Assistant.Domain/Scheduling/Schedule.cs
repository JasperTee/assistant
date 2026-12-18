namespace Assistant.Domain.Scheduling;

/// <summary>Derives stable occurrence keys. The execution store must enforce their uniqueness across workers.</summary>
public sealed class Schedule
{
    public Schedule(Guid id, Guid ownerId, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        if (id == Guid.Empty || ownerId == Guid.Empty)
        {
            throw new ArgumentException("Schedule and owner identifiers are required.");
        }

        Id = id;
        OwnerId = ownerId;
        TimeZone = timeZone;
    }

    public Guid Id { get; }
    public Guid OwnerId { get; }
    public TimeZoneInfo TimeZone { get; }
    public bool IsCancelled { get; private set; }

    public void Cancel() => IsCancelled = true;

    public Occurrence Due(DateTimeOffset intendedAt, DateTimeOffset now)
    {
        if (IsCancelled || intendedAt > now)
        {
            throw new AssistantException(AssistantError.InvalidTransition);
        }

        return new Occurrence(Id, intendedAt.ToUniversalTime());
    }
}
