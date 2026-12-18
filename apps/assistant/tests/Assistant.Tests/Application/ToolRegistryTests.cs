using Assistant.Application.Intelligence;
using Assistant.Application.Tools;
using Assistant.Contracts;
using Assistant.Domain.Authorization;
using Assistant.Domain.Intelligence;
using Housing.Contracts.V1;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class ToolRegistryTests
{
    [Fact]
    public void Register_DuplicateOrWrite_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => new ToolRegistry(new ReadScenario(), [Registration, Registration]));
        Assert.Throws<ArgumentException>(() => ToolDefinition.Read<string>(
            Schema with { Policy = Read with { Risk = RiskLevel.WriteSelf } }, ".*", (key, value) => true));
    }

    [Fact]
    public async Task List_UnregisteredToolsAreHidden()
    {
        ReadScenario s = new ReadScenario { Listed = [Schema, Schema with { Policy = Read with { Operation = "other" } }] };
        Assert.IsType<OutgoingMessage.Data<Invoice>>(await s.RunAsync(s.Text()));
        AgentContext.Tool visible = Assert.Single(Assert.Single(s.Prompts).Tools);
        Assert.Equal(new AgentContext.Tool(Read.Operation, Read.Version, Schema.InputSchema), visible);
    }

    [Fact]
    public async Task List_UntrustedServiceVersionRiskSchemaOrAmbiguity_NoDispatch()
    {
        ToolDefinition.Schema[][] substitutes =
        [
            [],
            [Schema, Schema],
            [Schema with { Service = "other" }],
            [Schema with { InputSchema = "other" }],
            [Schema with { OutputSchema = "other" }],
            [Schema with { Policy = Read with { Version = 2 } }],
            [Schema with { Policy = Read with { Risk = RiskLevel.External } }],
        ];
        foreach (ToolDefinition.Schema[] listed in substitutes)
        {
            ReadScenario s = new ReadScenario { Listed = listed };
            Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Command()));
            Assert.Equal(0, s.Invocations);
        }
    }

    [Fact]
    public async Task Resolve_InvalidProposal_FailsClosed()
    {
        ToolCall[] proposals =
        [
            Lookup with { Operation = "invoice.issue" },
            Lookup with { Version = 2 },
            Lookup with { Strategy = ExecutionStrategy.Retrieval },
            Lookup with { Strategy = ExecutionStrategy.BoundedAnalysis },
        ];
        foreach (ToolCall proposal in proposals)
        {
            ReadScenario s = new ReadScenario { Infer = _ => new ModelResult(new AgentReply.Propose(proposal), Usage) };
            Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
            Assert.Equal(0, s.Invocations);
        }
    }

    [Fact]
    public async Task Resolve_ReplacedSchemaWhilePlanning_CannotUseOldProposal()
    {
        ReadScenario s = new ReadScenario();
        s.Infer = _ =>
        {
            s.Listed = [Schema with { InputSchema = "replaced" }];
            return new ModelResult(new AgentReply.Propose(Lookup), Usage);
        };
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Equal(0, s.Invocations);
    }
}
