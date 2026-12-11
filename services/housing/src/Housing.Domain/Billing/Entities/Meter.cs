namespace Housing.Domain.Billing.Entities;

/// <summary>
/// A physical meter in one room for one metered charge type, such as its electricity or its water meter (ADR-31). A meter is never
/// shared, but it can be behind another room's (ADR-61). Replacing it retires it and installs a new one, so each meter keeps its own readings.
/// </summary>
public sealed class Meter
{
    private readonly List<MeterReading> _readings = [];

    internal Meter(Guid id, Guid chargeTypeId, DateOnly installedOn, int startValue)
        : this(id, chargeTypeId, installedOn)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startValue);
        _readings.Add(new MeterReading(installedOn, startValue));
    }

    // for EF Core, which loads the readings
    private Meter(Guid id, Guid chargeTypeId, DateOnly installedOn)
    {
        Id = id;
        ChargeTypeId = chargeTypeId;
        InstalledOn = installedOn;
    }

    /// <summary>The meter's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The metered item it measures, such as electricity.</summary>
    public Guid ChargeTypeId { get; }

    /// <summary>The room whose meter of the same charge type counts this one's usage too, or null (ADR-61); that room's bill takes it off.</summary>
    public Guid? BehindRoomId { get; private set; }

    /// <summary>The day it was installed; its first reading is on this day.</summary>
    public DateOnly InstalledOn { get; }

    /// <summary>The day it was taken out, or null while in use.</summary>
    public DateOnly? RetiredOn { get; private set; }

    /// <summary>Every reading, oldest first; the first is the install reading, or the oldest one kept (ADR-43).</summary>
    public IReadOnlyList<MeterReading> Readings => _readings.AsReadOnly();

    /// <summary>True while the meter is in use.</summary>
    public bool IsInUse => RetiredOn is null;

    // the room checks first that the two meters fit
    internal void PutBehind(Guid? roomId) => BehindRoomId = roomId;

    /// <summary>Record a reading. The bot checks it first and asks again; this is the last guard (ADR-10).</summary>
    /// <param name="readOn">The day it was read; not before the last reading.</param>
    /// <param name="value">The number on the meter; not lower than the last reading.</param>
    public void Record(DateOnly readOn, int value)
    {
        if (!IsInUse)
        {
            throw new InvoiceException(InvoiceException.MeterRetired, $"This meter was retired on {RetiredOn}.", [Id]);
        }

        MeterReading last = _readings[^1];
        if (readOn < last.ReadOn)
        {
            throw new InvoiceException(InvoiceException.ReadingBeforeLast, $"A reading on {readOn} cannot be before the last one on {last.ReadOn}.", [Id]);
        }

        if (value < last.Value)
        {
            throw new InvoiceException(InvoiceException.ReadingLowerThanLast, $"{value} is lower than the last reading {last.Value}.", [Id]);
        }

        _readings.Add(new MeterReading(readOn, value));
    }

    // the room checks first that the reading may go (ADR-39)
    internal void RemoveLastReading() => _readings.RemoveAt(_readings.Count - 1);

    /// <summary>
    /// Forget the readings older than a day, keeping the newest of them, where the usage after it starts; the data is kept two years
    /// at most (ADR-43). Issued invoices keep their own copy of the readings they billed.
    /// </summary>
    /// <param name="day">The first day whose readings are all kept.</param>
    public void ForgetReadingsBefore(DateOnly day)
    {
        int newestBefore = _readings.FindLastIndex(reading => reading.ReadOn < day);
        if (newestBefore > 0)
        {
            _readings.RemoveRange(0, newestBefore);
        }
    }

    /// <summary>Take the meter out of use with its final reading.</summary>
    /// <param name="retiredOn">The day it was taken out.</param>
    /// <param name="finalValue">The last number on the meter.</param>
    public void Retire(DateOnly retiredOn, int finalValue)
    {
        Record(retiredOn, finalValue);
        RetiredOn = retiredOn;
    }
}
