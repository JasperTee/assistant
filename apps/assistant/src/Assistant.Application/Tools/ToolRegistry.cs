using Assistant.Application.Ports;

namespace Assistant.Application.Tools;

public sealed class ToolRegistry
{
    internal IToolProvider Provider { get; }
    private readonly ToolDefinition[] _approved;

    public ToolRegistry(IToolProvider provider, IEnumerable<ToolDefinition> approved)
    {
        ArgumentNullException.ThrowIfNull(approved);
        Provider = provider;
        _approved = approved.ToArray();
        if (_approved.GroupBy(item => (item.Contract.Service, item.Contract.Policy.Operation)).Any(group => group.Count() > 1))
        {
            throw new ArgumentException("Ambiguous tool registration.", nameof(approved));
        }
    }

    internal static bool IsPermitted(ToolExecutor.Scope scope, RequestContext.Access access, ToolDefinition tool)
    {
        ToolPolicy policy = new ToolPolicy(scope.Role, scope.Audience, scope.Request.Channel, scope.Direct ? "command" : "text");
        DisclosurePolicy disclosure = scope.Direct ? access.ResultAccess : access.ModelAccess;
        return tool.Contract.Service == access.Service && policy.CanDiscover(tool.Contract.Policy, access.Grants, disclosure);
    }

    internal async Task<IReadOnlyList<ToolDefinition>> AvailableAsync(ToolExecutor.Scope scope,
        RequestContext.Access access, CancellationToken cancellationToken)
    {
        ToolDefinition[] permitted = _approved.Where(tool => IsPermitted(scope, access, tool)).ToArray();
        if (permitted.Length == 0)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        IReadOnlyList<ToolDefinition.Schema> listed = await Provider.ListAsync(access.Service, cancellationToken);
        return permitted.Where(tool => listed.Count(schema => schema.Service == access.Service
                && schema.Policy.Operation == tool.Contract.Policy.Operation) == 1
            && listed.Contains(tool.Contract)).ToArray();
    }

    internal static ToolDefinition Resolve(IReadOnlyList<ToolDefinition> available, ToolCall call)
    {
        if (call.Strategy != ExecutionStrategy.Direct)
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        return available.SingleOrDefault(tool => tool.Contract.Policy.Operation == call.Operation
            && tool.Contract.Policy.Version == call.Version) ?? throw new AssistantException(AssistantError.AccessDenied);
    }
}
