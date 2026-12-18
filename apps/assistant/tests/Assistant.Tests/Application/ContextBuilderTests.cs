using Assistant.Contracts;
using Assistant.Domain.Context;

namespace Assistant.Tests.Application;

public class ContextBuilderTests
{
    [Fact]
    public async Task Build_OnlyPermittedDataReachesModel()
    {
        ReadScenario s = new ReadScenario();
        Assert.IsType<OutgoingMessage.Data<InvoiceView>>(await s.RunAsync(s.Text()));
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
            Assert.IsType<OutgoingMessage.Data<InvoiceView>>(result);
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
}
