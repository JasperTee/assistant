namespace Assistant.Application.Ports;

public interface IModelGateway
{
    Task<ModelResult> GenerateAsync(AgentContext context, ResourceUsage limit, CancellationToken cancellationToken);
}
