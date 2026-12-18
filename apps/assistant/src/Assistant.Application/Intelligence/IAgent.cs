namespace Assistant.Application.Intelligence;

public interface IAgent
{
    AgentRole Role { get; }
    string Recipient { get; }
    ResourceUsage Limit { get; }

    /// <summary>The host revalidates the request after reservation and before disclosure.</summary>
    Task<ModelResult> ProposeAsync(AgentContext context, Guid ownerId, Guid taskId,
        Func<CancellationToken, Task> revalidate, CancellationToken cancellationToken);
}
