namespace Assistant.Domain;

/// <summary>A stable rule failure without private arguments or service details.</summary>
public sealed class AssistantException(AssistantError error) : Exception(error.ToString())
{
    public AssistantError Error { get; } = error;
}
