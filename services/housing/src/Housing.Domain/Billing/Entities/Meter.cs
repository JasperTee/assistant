namespace Housing.Domain.Billing.Entities;

/// <summary>A physical meter for one metered charge type. Rooms point to it; a shared meter has several rooms. Replacing a meter retires it and creates a new one, so each meter keeps its own history (ADR-13).</summary>
public sealed class Meter
{
    private readonly List<MeterReading> _readings = [];

    internal Meter(Guid id, Guid chargeTypeId, DateOnly installedOn, int startValue, SplitMode splitMode)
        : this(id, chargeTypeId, installedOn, splitMode)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(startValue);
        _readings.Add(new MeterReading(installedOn, startValue));
    }

    // for EF Core, which loads the readings
    private Meter(Guid id, Guid chargeTypeId, DateOnly installedOn, SplitMode splitMode)
    {
        Id = id;
        ChargeTypeId = chargeTypeId;
        InstalledOn = installedOn;
        SplitMode = splitMode;
    }

    /// <summary>The meter's id; never shown to users.</summary>
    public Guid Id { get; }

    /// <summary>The metered item it measures, such as electricity.</summary>
    public Guid ChargeTypeId { get; }

    /// <summary>The day it was installed; its first reading is on this day.</summary>
    public DateOnly InstalledOn { get; }

    /// <summary>How usage is split when several rooms share it.</summary>
    public SplitMode SplitMode { get; }

    /// <summary>The day it was taken out, or null while in use.</summary>
    public DateOnly? RetiredOn { get; private set; }

    /// <summary>Every reading, oldest first; the first is the install reading.</summary>
    public IReadOnlyList<MeterReading> Readings => _readings.AsReadOnly();

    /// <summary>True while the meter is in use.</summary>
    public bool IsInUse => RetiredOn is null;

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

    /// <summary>Take the meter out of use with its final reading.</summary>
    /// <param name="retiredOn">The day it was taken out.</param>
    /// <param name="finalValue">The last number on the meter.</param>
    public void Retire(DateOnly retiredOn, int finalValue)
    {
        Record(retiredOn, finalValue);
        RetiredOn = retiredOn;
    }
}
