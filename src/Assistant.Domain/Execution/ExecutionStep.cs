namespace Assistant.Domain.Execution;

public sealed class ExecutionStep
{
    internal ExecutionStep(string operation)
    {
        if (string.IsNullOrWhiteSpace(operation))
        {
            throw new AssistantException(AssistantException.InvalidOperationName);
        }

        Operation = operation;
    }

    public Guid Id { get; } = Guid.CreateVersion7();
    public string Operation { get; }
    public bool IsCompleted { get; private set; }

    public void Complete() => IsCompleted = true;
}
