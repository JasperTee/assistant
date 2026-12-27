using System.Text.Json;

namespace Assistant.Domain.Execution;

/// <summary>One tool invocation with its own identity and immutable input.</summary>
public sealed class ExecutionTask
{
    private static readonly JsonElement EmptyArguments = JsonElement.Parse("{}");

    public ExecutionTask(string operation) : this(operation, EmptyArguments)
    {
    }

    public ExecutionTask(string operation, JsonElement arguments)
    {
        if (string.IsNullOrWhiteSpace(operation))
        {
            throw new ExecutionException(ExecutionException.InvalidOperationName);
        }

        if (arguments.ValueKind != JsonValueKind.Object)
        {
            throw new ExecutionException(ExecutionException.InvalidArguments);
        }

        Operation = operation;
        Arguments = arguments.Clone();
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Operation { get; }
    public JsonElement Arguments { get; }
}
