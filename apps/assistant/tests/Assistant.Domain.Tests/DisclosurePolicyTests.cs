using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class DisclosurePolicyTests
{
    [Fact]
    public void Allows_OnlyConfiguredAudience_RequiresExactScope()
    {
        ContextScope allowed = new ContextScope(Guid.CreateVersion7(), "specialist", "local", "summarize");
        ContextScope[] audiences = [allowed];
        DisclosurePolicy policy = new DisclosurePolicy(allowed.OwnerId, audiences);
        audiences[0] = allowed with { Recipient = "other" };

        Assert.True(policy.Allows(allowed));
        Assert.False(policy.Allows(null));
        Assert.False(policy.Allows(audiences[0]));
        Assert.False(policy.Allows(allowed with { OwnerId = Guid.CreateVersion7() }));
        Assert.False(policy.Allows(allowed with { Role = "supervisor" }));
        Assert.False(policy.Allows(allowed with { Purpose = "send" }));
        Assert.False(new DisclosurePolicy(allowed.OwnerId, []).Allows(allowed));
        Assert.DoesNotContain(allowed.Recipient, allowed.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Constructor_ForeignAudience_RejectsWithoutPrivateDetails()
    {
        ContextScope foreign = new ContextScope(Guid.CreateVersion7(), "role", "private", "purpose");

        Expect(AssistantError.AccessDenied, () => _ = new DisclosurePolicy(Guid.CreateVersion7(), [foreign]));
    }
}
