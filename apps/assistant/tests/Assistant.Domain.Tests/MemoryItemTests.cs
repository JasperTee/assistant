using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class MemoryItemTests
{
    private readonly ContextScope _reader = new ContextScope(Guid.CreateVersion7(), "assistant", "owner", "reply");

    [Theory]
    [InlineData(ContextKind.Preference)]
    [InlineData(ContextKind.Decision)]
    [InlineData(ContextKind.ProjectNote)]
    public void Resolve_RequiresConfirmedRevisionAudienceAndLifetime(ContextKind kind)
    {
        MemoryItem item = Create(kind);
        Assert.Equal(MemoryStatus.Proposed, item.Status);
        Assert.Null(item.Resolve(_reader, Now));
        DateTimeOffset at = Now.AddSeconds(1);
        Guid revision = item.RevisionId!.Value;
        item.Confirm(_reader.OwnerId, revision, at);
        Assert.Null(item.Resolve(_reader, Now));
        Assert.Null(item.Resolve(_reader with { Recipient = "other" }, at));
        Assert.Null(item.Resolve(_reader with { OwnerId = Guid.CreateVersion7() }, at));
        ContextReference reference = Assert.IsType<ContextReference>(item.Resolve(_reader, at));
        Assert.Equal(kind, reference.Kind);
        Assert.Equal(revision, reference.RevisionId);
        Assert.Equal(nameof(ContextReference), reference.ToString());
        Assert.Null(item.Resolve(_reader, item.ExpiresAt));
        Expect(AssistantError.InvalidMemory, () => item.Confirm(_reader.OwnerId, revision, at));
    }

    [Fact]
    public void Create_RequiresProvenanceValidLifetimeAndMemoryKind()
    {
        Expect(AssistantError.InvalidMemory, () => Create(ContextKind.AssistantTurn));
        Expect(AssistantError.InvalidContext, () => _ = new MemoryItem(Guid.CreateVersion7(), Policy(),
            ContextKind.Preference, Guid.CreateVersion7(), Guid.Empty, Now, Now.AddDays(1)));
        Expect(AssistantError.InvalidContext, () => _ = new MemoryItem(Guid.CreateVersion7(), Policy(),
            ContextKind.Preference, Guid.CreateVersion7(), Guid.CreateVersion7(), Now, Now));
    }

    [Fact]
    public void Confirm_WrongOwnerOrTime_LeavesProposalUnconfirmed()
    {
        MemoryItem item = Create();
        Guid revision = item.RevisionId!.Value;
        Expect(AssistantError.AccessDenied, () => item.Confirm(Guid.CreateVersion7(), revision, Now));
        Expect(AssistantError.InvalidMemory, () => item.Confirm(_reader.OwnerId, revision, Now.AddTicks(-1)));
        Expect(AssistantError.InvalidMemory, () => item.Confirm(_reader.OwnerId, revision, item.ExpiresAt));
        Assert.Equal(MemoryStatus.Proposed, item.Status);
    }

    [Fact]
    public void Correct_RequiresFreshConfirmationAndReplacesAudienceAndEvidence()
    {
        MemoryItem item = Create();
        Guid initial = item.RevisionId!.Value;
        item.Confirm(_reader.OwnerId, initial, Now);
        ContextScope next = _reader with { Purpose = "review" };
        Guid content = Guid.CreateVersion7();
        Guid evidence = Guid.CreateVersion7();
        item.Correct(_reader.OwnerId, initial, new DisclosurePolicy(_reader.OwnerId, [next]),
            content, evidence, Now, Now.AddDays(2));
        Assert.Null(item.Resolve(next, Now));
        Expect(AssistantError.StaleRevision, () => item.Confirm(_reader.OwnerId, initial, Now));
        Expect(AssistantError.StaleRevision, () => item.Forget(_reader.OwnerId, initial));
        Guid current = item.RevisionId!.Value;
        item.Confirm(_reader.OwnerId, current, Now);
        Assert.Null(item.Resolve(_reader, Now));
        Assert.Equal(new ContextReference(item.Id, current, content, evidence, item.Kind), item.Resolve(next, Now));
    }

    [Fact]
    public void Correct_CannotTransferOwnershipOrReplaceWithInvalidEvidence()
    {
        MemoryItem item = Create();
        Guid revision = item.RevisionId!.Value;
        item.Confirm(_reader.OwnerId, revision, Now);
        ContextReference? original = item.Resolve(_reader, Now);
        Expect(AssistantError.AccessDenied, () => item.Correct(_reader.OwnerId, revision,
            new DisclosurePolicy(Guid.CreateVersion7(), []), Guid.CreateVersion7(), Guid.CreateVersion7(), Now, item.ExpiresAt));
        Expect(AssistantError.InvalidContext, () => item.Correct(_reader.OwnerId, revision,
            Policy(), Guid.CreateVersion7(), Guid.Empty, Now, item.ExpiresAt));
        Expect(AssistantError.AccessDenied, () => item.Forget(Guid.CreateVersion7(), revision));
        Assert.Equal(original, item.Resolve(_reader, Now));
    }

    [Fact]
    public void Forget_PreventsReplayOfEveryMutation()
    {
        MemoryItem item = Create();
        Guid revision = item.RevisionId!.Value;
        item.Confirm(_reader.OwnerId, revision, Now);
        item.Forget(_reader.OwnerId, revision);
        Assert.Equal(MemoryStatus.Forgotten, item.Status);
        Assert.Null(item.RevisionId);
        Assert.Null(item.Resolve(_reader, Now));
        Expect(AssistantError.StaleRevision, () => item.Confirm(_reader.OwnerId, revision, Now));
        Expect(AssistantError.StaleRevision, () => item.Correct(_reader.OwnerId, revision,
            Policy(), Guid.CreateVersion7(), Guid.CreateVersion7(), Now, item.ExpiresAt));
        Expect(AssistantError.StaleRevision, () => item.Forget(_reader.OwnerId, revision));
    }

    [Fact]
    public void Correct_ParallelReplacements_OnlyOneCanConsumeTheRevision()
    {
        MemoryItem item = Create();
        Guid initial = item.RevisionId!.Value;
        item.Confirm(_reader.OwnerId, initial, Now);
        int accepted = 0;
        Parallel.For(0, 12, index =>
        {
            try
            {
                item.Correct(_reader.OwnerId, initial, Policy(), Guid.CreateVersion7(), Guid.CreateVersion7(),
                    Now, Now.AddDays(1));
                Interlocked.Increment(ref accepted);
            }
            catch (AssistantException error) when (error.Error == AssistantError.StaleRevision)
            {
                // Another caller already replaced this version.
            }
        });
        Assert.Equal(1, accepted);
        Assert.NotEqual(initial, item.RevisionId);
        Assert.Null(item.Resolve(_reader, Now));
    }

    private DisclosurePolicy Policy() => new DisclosurePolicy(_reader.OwnerId, [_reader]);

    private MemoryItem Create(ContextKind kind = ContextKind.Preference) =>
        new MemoryItem(Guid.CreateVersion7(), Policy(), kind, Guid.CreateVersion7(), Guid.CreateVersion7(), Now, Now.AddDays(1));
}
