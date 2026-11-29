namespace Housing.Domain.Exceptions;

/// <summary>A business rule about a meter or its readings was broken (ADR-15).</summary>
public sealed class MeterException : HousingException
{
    /// <summary>Create the exception.</summary>
    /// <param name="code">Which rule.</param>
    /// <param name="message">What happened, in plain English.</param>
    /// <param name="meterIds">The meters involved, such as those missing a reading; empty if none.</param>
    public MeterException(HousingErrorCode code, string message, IReadOnlyList<Guid>? meterIds = null)
        : base(code, message)
    {
        MeterIds = meterIds ?? [];
    }

    /// <summary>The meters involved; for <see cref="HousingErrorCode.MissingReading"/>, the meters that need a new reading.</summary>
    public IReadOnlyList<Guid> MeterIds { get; }
}
