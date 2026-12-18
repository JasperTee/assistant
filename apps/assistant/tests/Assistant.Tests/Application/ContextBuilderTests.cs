using Assistant.Application.Intelligence;
using Assistant.Contracts;
using Assistant.Domain.Budget;
using Assistant.Domain.Context;
using Housing.Contracts.V1;

namespace Assistant.Tests.Application;

public class ContextBuilderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Build_DeadlineDuringFirstProjection_StopsBeforeNextRead(bool specialist)
    {
        ReadScenario s = new ReadScenario { Required = true };
        ReadScenario first = new ReadScenario { Access = s.Access };
        s.ExtraCandidate = new ContextCandidate(first, first.Revision!, 5, true);
        s.Infer = _ => new ModelResult(new AgentReply.Assignment("specialist"), ReadScenario.Usage);
        int reads = 0;
        int lastRead = specialist ? 3 : 1;
        s.OnRead = () =>
        {
            if (++reads == lastRead)
            {
                s.Now = s.Request.Deadline;
            }
        };

        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await s.RunAsync(s.Text()));
        Assert.Equal(lastRead, reads);
        Assert.Equal(specialist ? 1 : 0, s.Reservations);
        Assert.Equal(s.Reservations, s.Prompts.Count);
        Assert.Equal(s.Reservations, s.Charges.Count);
        Assert.All(s.Charges.Values, charge => Assert.Equal(new ResourceUsage(40, 1, 4), charge));
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Build_OnlyPermittedDataReachesModel()
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Data<Invoice>>(await s.RunAsync(s.Text()));
        Assert.Equal("short replies", Assert.Single(Assert.Single(s.Prompts).Evidence));
        Assert.Equal(s.Audience("supervisor"), Assert.Single(s.Audiences));
    }

    [Fact]
    public async Task Build_ConflictingSourcesForOneRevision_CannotHideRequiredEvidence()
    {
        ReadScenario s = new ReadScenario { Required = true };
        ReadScenario stale = new ReadScenario { Revision = null };
        s.ExtraCandidate = new ContextCandidate(stale, s.Revision!, 1, false);

        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Empty(s.Prompts);
        Assert.Equal(0, s.Invocations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Build_ChangedDuringRead_StopsForRequiredAndDropsOptional(bool required)
    {
        ReadScenario s = new ReadScenario { Required = required };
        s.OnRead = () => s.Revision = s.Revision! with { RevisionId = Guid.CreateVersion7() };
        OutgoingMessage result = await s.RunAsync(s.Text());
        if (required)
        {
            Assert.IsType<OutgoingMessage.Failed>(result);
            Assert.Empty(s.Prompts);
            Assert.Equal(0, s.Invocations);
        }
        else
        {
            Assert.IsType<OutgoingMessage.Data<Invoice>>(result);
            Assert.Empty(Assert.Single(s.Prompts).Evidence);
        }
    }

    [Fact]
    public async Task Build_RequiredContentExceedsWindow_StopsBeforeReservation()
    {
        ReadScenario s = new ReadScenario { Tokens = 61, Required = true };
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.LimitReached), await s.RunAsync(s.Text()));
        Assert.Equal(0, s.Reservations);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Build_RevokedAfterReservation_NoDisclosure()
    {
        ReadScenario s = new ReadScenario();
        s.OnReserve = () => s.Revision = null;
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Empty(s.Prompts);
        Assert.Equal(0, s.Invocations);
    }

    [Fact]
    public async Task Build_UnapprovedAudience_DoesNotReadContext()
    {
        ReadScenario s = new ReadScenario();
        s.Access = s.Access with
        {
            ModelAccess = new DisclosurePolicy(s.Request.Delivery.OwnerId,
            [s.Audience("supervisor") with { Purpose = "other" }])
        };
        Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Text()));
        Assert.Empty(s.Audiences);
        Assert.Empty(s.Prompts);
        Assert.Equal(0, s.Invocations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Build_SecondSourceRevokedBeforeRead_NeverRequestsIt(bool required)
    {
        ReadScenario s = new ReadScenario { Required = required };
        ReadScenario first = new ReadScenario { Access = s.Access };
        s.ExtraCandidate = new ContextCandidate(first, first.Revision!, 5, true);
        int reads = 0;
        s.OnRead = () =>
        {
            reads++;
            s.Revision = null;
        };

        OutgoingMessage result = await s.RunAsync(s.Text());
        Assert.Equal(1, reads);
        if (required)
        {
            Assert.IsType<OutgoingMessage.Failed>(result);
            Assert.Empty(s.Prompts);
            Assert.Equal(0, s.Reservations);
            Assert.Equal(0, s.Invocations);
        }
        else
        {
            Assert.IsType<OutgoingMessage.Data<Invoice>>(result);
            Assert.Single(Assert.Single(s.Prompts).Evidence);
            Assert.Equal(1, s.Invocations);
        }
    }
}
