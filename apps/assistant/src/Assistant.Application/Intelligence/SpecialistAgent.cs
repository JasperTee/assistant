using Assistant.Application.Ports;

namespace Assistant.Application.Intelligence;

public sealed class SpecialistAgent(AgentRole role, string recipient, ResourceUsage limit, IModelGateway gateway,
    IUsageLedger ledger) : Agent(role, recipient, limit, gateway, ledger)
{
    protected override bool Accepts(AgentReply reply) =>
        reply is AgentReply.Clarify or AgentReply.Propose { Call: not null };
}
