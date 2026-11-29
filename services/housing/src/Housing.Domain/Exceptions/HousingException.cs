namespace Housing.Domain.Exceptions;

/// <summary>
/// The root of the housing service's exceptions: a business rule was broken (ADR-15). Catch it to handle every rule at once,
/// or catch one concept's exception. Mistakes in the calling code (null, negative price) stay .NET argument exceptions.
/// The message is English; the bot's LLM explains it to the owner.
/// </summary>
public abstract class HousingException : Exception
{
    /// <summary>Create the exception.</summary>
    /// <param name="code">Which rule was broken.</param>
    /// <param name="message">What happened, in plain English, naming the room, person or meter.</param>
    protected HousingException(HousingErrorCode code, string message)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Which rule was broken.</summary>
    public HousingErrorCode Code { get; }
}
