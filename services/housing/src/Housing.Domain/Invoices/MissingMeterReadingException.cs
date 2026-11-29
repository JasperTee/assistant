namespace Housing.Domain.Invoices;

/// <summary>Thrown when an invoice is made for a let room whose meter has no new reading (ADR-13). The bot asks the owner for the readings.</summary>
public sealed class MissingMeterReadingException : Exception
{
    /// <summary>Create the exception with no meters listed.</summary>
    public MissingMeterReadingException()
        : this([])
    {
    }

    /// <summary>Create the exception with a message and no meters listed.</summary>
    /// <param name="message">The message.</param>
    public MissingMeterReadingException(string message)
        : base(message)
    {
        MeterIds = [];
    }

    /// <summary>Create the exception with a message and an inner exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public MissingMeterReadingException(string message, Exception innerException)
        : base(message, innerException)
    {
        MeterIds = [];
    }

    /// <summary>Create the exception for the meters that need a reading.</summary>
    /// <param name="meterIds">The meters with no new reading.</param>
    public MissingMeterReadingException(IReadOnlyList<Id<Meter>> meterIds)
        : base($"{meterIds.Count} meter(s) need a new reading before the invoice can be made.")
    {
        MeterIds = meterIds;
    }

    /// <summary>The meters with no new reading.</summary>
    public IReadOnlyList<Id<Meter>> MeterIds { get; }
}
