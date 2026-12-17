using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ToolPolicyTests
{
    private readonly ContextScope _audience = new ContextScope(Guid.CreateVersion7(), "assistant", "model", "plan");

    [Theory]
    [InlineData("chat", "text", true)]
    [InlineData("api", "file", true)]
    [InlineData("chat", "file", false)]
    [InlineData("api", "text", false)]
    [InlineData("other", "text", false)]
    public void CanDiscover_UsesExactChannelAndInputPair(string channel, string inputKind, bool expected)
    {
        Capability[] allowed = [new Capability(Read, "chat", "text"), new Capability(Read, "api", "file")];
        AgentRole role = new AgentRole(_audience.Role, allowed);
        allowed[0] = new Capability(Write, "chat", "text");
        ToolPolicy tools = new ToolPolicy(role, _audience, channel, inputKind);
        ActionScope current = new ActionScope(_audience.OwnerId, [Read, Write]);
        DisclosurePolicy schema = new DisclosurePolicy(_audience.OwnerId, [_audience]);
        Assert.Equal(expected, tools.CanDiscover(Read, current, schema));
        Assert.False(tools.CanDiscover(Write, current, schema));
    }

    [Fact]
    public void CanDiscover_RechecksOwnerGrantRiskVersionAndSchemaAudience()
    {
        ToolPolicy tools = new ToolPolicy(Role(Read), _audience, "chat", "text");
        ActionScope current = new ActionScope(_audience.OwnerId, [Read]);
        DisclosurePolicy schema = new DisclosurePolicy(_audience.OwnerId, [_audience]);
        Assert.True(tools.CanDiscover(Read, current, schema));
        Assert.False(tools.CanDiscover(Read, new ActionScope(Guid.CreateVersion7(), [Read]), schema));
        Assert.False(tools.CanDiscover(Read, new ActionScope(_audience.OwnerId, []), schema));
        Assert.False(tools.CanDiscover(Read, current, new DisclosurePolicy(_audience.OwnerId,
            [_audience with { Recipient = "other" }])));
        foreach (ActionPolicy changed in new[] { Read with { Version = 2 }, Read with { Risk = RiskLevel.WriteSelf } })
        {
            Assert.False(tools.CanDiscover(changed, current, schema));
            Assert.False(tools.CanDiscover(Read, new ActionScope(_audience.OwnerId, [changed]), schema));
            Assert.False(tools.CanDiscover(changed, new ActionScope(_audience.OwnerId, [changed]), schema));
        }
    }

    [Fact]
    public void Create_InvalidCapabilitiesAndRoleMismatch_FailClosed()
    {
        Expect(AssistantError.InvalidCapability, () => Role(Read with { Risk = RiskLevel.Forbidden }));
        Expect(AssistantError.InvalidCapability, () => Role(Read with { Risk = (RiskLevel)100 }));
        Expect(AssistantError.InvalidCapability, () => Role(Read with { Version = 0 }));
        Expect(AssistantError.InvalidCapability, () => _ = new AgentRole("role", [new Capability(Read, "", "text")]));
        Expect(AssistantError.AccessDenied, () =>
            _ = new ToolPolicy(Role(Read), _audience with { Role = "other" }, "chat", "text"));
    }

    [Fact]
    public void CanDiscover_VisibleWriteStillRequiresApprovalAndCurrentGrant()
    {
        ExecutionStep step = Step(Write);
        Scenario scenario = new Scenario(step);
        ContextScope audience = _audience with { OwnerId = scenario.Scope.OwnerId };
        ToolPolicy tools = new ToolPolicy(Role(Write), audience, "chat", "text");
        Assert.True(tools.CanDiscover(Write, scenario.Scope, new DisclosurePolicy(audience.OwnerId, [audience])));
        ActionBinding action = scenario.Bind(step);
        Expect(AssistantError.InvalidApproval, () => scenario.Work.Start(action, scenario.Scope, default, Now));
        Expect(AssistantError.AccessDenied, () =>
            scenario.Work.Start(action, new ActionScope(audience.OwnerId, []), default, Now));
    }

    private AgentRole Role(ActionPolicy policy) =>
        new AgentRole(_audience.Role, [new Capability(policy, "chat", "text")]);
}
