namespace Housing.Domain.Exceptions;

/// <summary>A rule about billing was broken: an invoice, a charge item or a meter; codes 3xx (ADR-15).</summary>
public sealed class InvoiceException : HousingException
{
    /// <summary>Create the exception.</summary>
    /// <param name="code">Which rule, 300 to 399.</param>
    /// <param name="message">What happened, in plain English.</param>
    /// <param name="meterIds">The meters involved, such as those missing a reading; empty if none.</param>
    public InvoiceException(HousingErrorCode code, string message, IReadOnlyList<Guid>? meterIds = null)
        : base(code, message, 300)
    {
        MeterIds = meterIds ?? [];
    }

    /// <summary>The meters involved; for <see cref="HousingErrorCode.MissingReading"/>, the meters that need a new reading.</summary>
    public IReadOnlyList<Guid> MeterIds { get; }
}
