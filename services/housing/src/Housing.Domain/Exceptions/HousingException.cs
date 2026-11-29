namespace Housing.Domain.Exceptions;

/// <summary>
/// The root of the housing service's exceptions: a business rule was broken (ADR-15). Catch it to handle every rule at once,
/// or catch one of the three kinds; each kind lists its own rules as static fields. Mistakes in the calling code
/// (null, negative price) stay .NET argument exceptions. Messages are English; the bot's LLM explains them to the owner.
/// </summary>
public abstract class HousingException : Exception
{
    /// <summary>Create the exception; the rule must belong to this kind (its hundreds digit).</summary>
    /// <param name="error">Which rule was broken.</param>
    /// <param name="message">Facts the caller may not know (the last reading, the other room, a date); null to use the rule's explanation.</param>
    /// <param name="firstCode">The first code of this kind, such as 100.</param>
    protected HousingException(HousingError error, string? message, int firstCode)
        : base(message ?? error?.Explanation)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.Code < firstCode || error.Code > firstCode + 99)
        {
            throw new ArgumentOutOfRangeException(nameof(error), error.Code, $"{GetType().Name} takes rules {firstCode} to {firstCode + 99}.");
        }

        Error = error;
    }

    /// <summary>Which rule was broken: its number and its explanation.</summary>
    public HousingError Error { get; }
}
