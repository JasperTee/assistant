using Assistant.Application.Context;
using Assistant.Application.Execution;
using Assistant.Application.Intelligence;
using Assistant.Application.Ports;
using Assistant.Application.Tools;
using Assistant.Application.UseCases.Conversations;
using Assistant.Application.UseCases.Housing;
using Assistant.Contracts;
using Assistant.Domain.Authorization;
using Assistant.Domain.Budget;
using Assistant.Domain.Context;
using Assistant.Domain.Intelligence;
using Assistant.Domain.Reliability;
using Assistant.Domain.Tools;
using Housing.Contracts.V1;

namespace Assistant.Tests.Application;

internal sealed class ReadScenario : TimeProvider, IAccessResolver, IContextReader, IModelGateway, IToolProvider, IUsageLedger, IContextSource
{
    internal static readonly ActionPolicy Read = new ActionPolicy("invoice.get", 1, RiskLevel.Read);
    internal static readonly ToolDefinition.Schema Schema = new ToolDefinition.Schema("service", Read,
        InvoiceToolProvider.LocalSchema("get-invoice-request"), InvoiceToolProvider.LocalSchema("invoice"));
    internal static readonly ToolCall Lookup = new ToolCall(Read.Operation, 1, "INV-017");
    internal static readonly Invoice SampleInvoice = new Invoice("INV-017", 2026, 1, InvoiceStatus.Issued,
        120.13m, 20.10m, 100.03m, new DateOnly(2026, 1, 4), null);
    internal static readonly ToolDefinition Registration = ToolDefinition.Read<Invoice>(Schema,
        "(INV-[0-9]+|[0-9]{4}-[0-9]{2}-[0-9]{3})", (key, value) =>
            key == value.Number && Enum.IsDefined(value.Status)
            && value.Year is >= 1 and <= 9999 && value.Month is >= 1 and <= 12,
        error => error.Reason == OutgoingMessage.Failure.Refused && error.RuleCode is null or > 0
            && (error.Violations is null || error.Violations.All(item => item is { Code: > 0, Subject: "area" or "room" })));
    internal static readonly ResourceUsage Limit = new ResourceUsage(100, 1, 10);
    internal static readonly ModelResult.Usage Usage = new ModelResult.Usage(34, 5, 6, 4);

    internal ReadScenario()
    {
        Guid owner = Guid.CreateVersion7();
        ContextScope delivery = new ContextScope(owner, "direct", "owner", "reply");
        Request = new RequestContext(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "chat",
            "private", delivery, Now.AddMinutes(2), new ResourceUsage(200, 3, 20));
        Access = new RequestContext.Access(Guid.CreateVersion7(), Request.PrincipalId, Request.ConversationId, "chat",
            "private", Schema.Service, Guid.CreateVersion7(), new ActionScope(owner, [Read]),
            new DisclosurePolicy(owner, [Audience("supervisor"), Audience("specialist")]),
            new DisclosurePolicy(owner, [delivery]));
    }

    internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
    internal RequestContext Request { get; set; }
    internal RequestContext.Access Access { get; set; }
    internal bool Denied { get; set; }
    internal bool Funded { get; set; } = true;
    internal ContextCandidate? ExtraCandidate { get; set; }
    internal bool Required { get; set; }
    internal int Tokens { get; set; } = 12;
    internal int Invocations { get; private set; }
    internal int Reservations { get; private set; }
    internal List<AgentContext> Prompts { get; } = [];
    internal Dictionary<Guid, ResourceUsage?> Charges { get; } = [];
    internal List<ContextScope> Audiences { get; } = [];
    internal ContextReference? Revision { get; set; } = new ContextReference(Guid.CreateVersion7(), Guid.CreateVersion7(),
        Guid.CreateVersion7(), Guid.CreateVersion7(), ContextKind.Preference);
    internal IReadOnlyList<ToolDefinition.Schema> Listed { get; set; } = [Schema];
    internal Action? OnRead { get; set; }
    internal Action? OnReserve { get; set; }
    internal Action? OnDispatch { get; set; }
    internal Func<AgentContext, ModelResult> Infer { get; set; } = _ => new ModelResult(new AgentReply.Propose(Lookup), Usage);
    internal Func<Attempt, ToolResult>? Respond { get; set; }

    internal GetInvoice Invoices(IToolProvider? provider = null)
    {
        AgentRole direct = new AgentRole("direct", [new Capability(Read, "chat", "command")]);
        ToolRegistry registry = new ToolRegistry(provider ?? this, [Registration]);
        return new GetInvoice(new ToolExecutor(registry, this, this), direct);
    }

    internal ProcessMessage Conversations(GetInvoice invoices, IModelGateway? gateway = null)
    {
        AgentRole supervisor = new AgentRole("supervisor", [new Capability(Read, "chat", "text")]);
        AgentRole specialist = new AgentRole("specialist", [new Capability(Read, "chat", "text")]);
        Orchestrator orchestrator = new Orchestrator(new ContextBuilder(this, this, 80, 10, 10),
            new SupervisorAgent(supervisor, "model", Limit, gateway ?? this, this),
            [new SpecialistAgent(specialist, "model", Limit, gateway ?? this, this)]);
        return new ProcessMessage(invoices, orchestrator);
    }

    internal IAssistant Create(IModelGateway? gateway = null, IToolProvider? provider = null)
    {
        GetInvoice invoices = Invoices(provider);
        return new AssistantEndpoint(invoices, Conversations(invoices, gateway));
    }

    internal ContextScope Audience(string role) => new ContextScope(Request.Delivery.OwnerId, role, "model", "plan");
    internal IncomingMessage.Command Command() => new IncomingMessage.Command(Guid.CreateVersion7(), Request.ConversationId,
        Now, Read.Operation, Read.Version, Lookup.Key);
    internal IncomingMessage.Text Text(string content = "Read INV-017 please") =>
        new IncomingMessage.Text(Guid.CreateVersion7(), Request.ConversationId, Now, content);

    internal Task<OutgoingMessage> RunAsync(IncomingMessage message, CancellationToken cancellationToken = default) =>
        Create().HandleAsync(message, Request, cancellationToken);

    public override DateTimeOffset GetUtcNow() => Now;

    public Task<RequestContext.Access?> ResolveAsync(RequestContext request, CancellationToken cancellationToken) =>
        Task.FromResult<RequestContext.Access?>(Denied ? null : Access);

    public Task<IReadOnlyList<ToolDefinition.Schema>> ListAsync(string service, CancellationToken cancellationToken) =>
        Task.FromResult(Listed);

    public Task<ToolResult> InvokeAsync(ToolDefinition.Schema expected, ToolCall proposal, Guid serviceOwnerId,
        Attempt attempt, CancellationToken cancellationToken)
    {
        Invocations++;
        OnDispatch?.Invoke();
        if (expected != Schema || proposal != Lookup || serviceOwnerId != Access.ServiceOwnerId || attempt.Operation.TaskId != Request.TaskId)
        {
            throw new InvalidOperationException("Wrong dispatch.");
        }

        return Task.FromResult(Respond?.Invoke(attempt) ?? new ToolResult.Data<Invoice>(Schema, serviceOwnerId, attempt.Id, SampleInvoice));
    }

    public ContextReference? Resolve(ContextScope audience, DateTimeOffset now) =>
        Access.ModelAccess.Allows(audience) ? Revision : null;

    public Task<IContextReader.Input> ListCandidatesAsync(IncomingMessage.Text message, ContextScope audience,
        IReadOnlyList<AgentContext.Tool> tools, CancellationToken cancellationToken)
    {
        Audiences.Add(audience);
        ContextCandidate[] candidates = Revision is null ? [] : [new ContextCandidate(this, Revision, Tokens, Required)];
        if (ExtraCandidate is not null)
        {
            candidates = [ExtraCandidate, .. candidates];
        }

        return Task.FromResult(new IContextReader.Input(message.Content, 20, candidates));
    }

    public Task<IContextReader.Projection?> ReadRevisionAsync(ContextReference revision, ContextScope audience,
        CancellationToken cancellationToken)
    {
        OnRead?.Invoke();
        return Task.FromResult<IContextReader.Projection?>(new IContextReader.Projection(revision, "short replies"));
    }

    public Task<ModelResult> GenerateAsync(AgentContext context, ResourceUsage limit, CancellationToken cancellationToken)
    {
        Prompts.Add(context);
        return Task.FromResult(Infer(context));
    }

    public Task<bool> ReserveAsync(Guid ownerId, Guid taskId, Guid invocationId, ResourceUsage maximum, CancellationToken cancellationToken)
    {
        Reservations++;
        OnReserve?.Invoke();
        return Task.FromResult(Funded && ownerId == Request.Delivery.OwnerId && taskId == Request.TaskId && maximum == Limit);
    }

    public Task SettleAsync(Guid invocationId, ResourceUsage measured, CancellationToken cancellationToken)
    {
        Charges.Add(invocationId, measured);
        return Task.CompletedTask;
    }

    public Task MarkUnknownAsync(Guid invocationId, CancellationToken cancellationToken)
    {
        Charges.Add(invocationId, null);
        return Task.CompletedTask;
    }
}
