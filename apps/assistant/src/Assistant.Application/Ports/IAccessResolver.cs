namespace Assistant.Application.Ports;

public interface IAccessResolver
{
    Task<RequestContext.Access?> ResolveAsync(RequestContext request, CancellationToken cancellationToken);
}
