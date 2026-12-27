namespace Assistant.Domain;

/// <summary>Base class for the assistant's own domain, application and infrastructure failures.</summary>
public abstract class AssistantException : Exception
{
    protected AssistantException(AssistantError error, string? message, int firstCode)
        : base(message ?? error?.Explanation)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error.Code < firstCode || error.Code > firstCode + 99)
        {
            throw new ArgumentOutOfRangeException(nameof(error), error.Code,
                $"{GetType().Name} accepts rule codes from {firstCode} to {firstCode + 99}.");
        }

        Error = error;
    }

    public AssistantError Error { get; }
}
