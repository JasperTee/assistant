namespace Housing.Domain.Exceptions;

/// <summary>
/// The root of the housing service's exceptions: a business rule was broken (ADR-15). Catch it to handle every rule at once,
/// or catch one of the three kinds. Mistakes in the calling code (null, negative price) stay .NET argument exceptions.
/// The message is English; the bot's LLM explains it to the owner.
/// </summary>
public abstract class HousingException : Exception
{
    /// <summary>Create the exception; the code must be in the range of the exception's kind.</summary>
    /// <param name="code">Which rule was broken.</param>
    /// <param name="message">What happened, in plain English, naming the room, person or meter.</param>
    /// <param name="firstCode">The lowest code this kind accepts, such as 100.</param>
    protected HousingException(HousingErrorCode code, string message, int firstCode)
        : base(message)
    {
        if ((int)code < firstCode || (int)code >= firstCode + 100)
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, $"{GetType().Name} takes codes {firstCode} to {firstCode + 99}.");
        }

        Code = code;
    }

    /// <summary>Which rule was broken; the hundreds digit tells the kind, like HTTP status codes.</summary>
    public HousingErrorCode Code { get; }
}
