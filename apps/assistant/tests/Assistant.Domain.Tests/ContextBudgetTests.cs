using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ContextBudgetTests
{
    private readonly ContextScope _reader = new ContextScope(Guid.CreateVersion7(), "assistant", "owner", "reply");
    private readonly ContextBudget _budget = new ContextBudget(100, 90, 20, 10, 10);

    [Fact]
    public void Create_ReservesOutputAndOverheadWithinBothLimits()
    {
        Assert.Equal(60, _budget.AvailableTokens);
        Assert.Equal(40, new ContextBudget(100, 50, 20, 10, 10).AvailableTokens);
        Assert.Equal(0, new ContextBudget(100, 90, 80, 10, 10).AvailableTokens);
        Expect(AssistantError.InsufficientBudget, () => _ = new ContextBudget(10, 5, 0, 0, 6));
        Expect(AssistantError.InsufficientBudget, () =>
            _ = new ContextBudget(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ContextBudget(10, 10, -1, 0, 0));
    }

    [Fact]
    public void Select_PrioritizesEssentialsThenFitsOptionalSourcesInRankOrder()
    {
        ContextCandidate large = Candidate(41);
        ContextCandidate first = Candidate(30);
        ContextCandidate essential = Candidate(20, true);
        ContextCandidate last = Candidate(10);
        ContextCandidate extra = Candidate(1);
        IReadOnlyList<ContextReference> result = _budget.Select(_reader, Now, [large, first, essential, last, extra]);
        Assert.Equal([essential.Revision, first.Revision, last.Revision], result);
    }

    [Fact]
    public void Select_RejectsUnusableEssentialsWithoutSpendingTheNextCall()
    {
        ContextCandidate essential = Candidate(60, true);
        Expect(AssistantError.InsufficientBudget, () => _budget.Select(_reader, Now, [essential, Candidate(1, true)]));
        Expect(AssistantError.ContextUnavailable, () =>
            _budget.Select(_reader with { Purpose = "other" }, Now, [essential]));
        Expect(AssistantError.ContextUnavailable, () => _budget.Select(_reader, Now.AddDays(1), [essential]));
        Assert.Equal(essential.Revision, Assert.Single(_budget.Select(_reader, Now, [essential])));
    }

    [Fact]
    public void Select_DuplicateSourceOrInvalidEstimate_Fails()
    {
        ContextCandidate valid = Candidate(1);
        Expect(AssistantError.InvalidContext, () => _budget.Select(_reader, Now, [valid, valid]));
        Expect(AssistantError.InvalidContext, () => _budget.Select(_reader, Now, [valid with { Tokens = 0 }]));
        Expect(AssistantError.InvalidContext, () => _budget.Select(_reader, Now, [null!]));
    }

    [Fact]
    public void Select_RejectsOldTokenEstimatesAfterCorrectionAndForgetting()
    {
        ContextCandidate original = Candidate(1, true);
        MemoryItem memory = Assert.IsType<MemoryItem>(original.Source);
        ContextReference selected = Assert.Single(_budget.Select(_reader, Now, [original]));
        memory.Correct(_reader.OwnerId, selected.RevisionId, Policy(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            Now, Now.AddDays(1));
        memory.Confirm(_reader.OwnerId, memory.RevisionId!.Value, Now);
        Expect(AssistantError.ContextUnavailable, () => _budget.Select(_reader, Now, [original]));
        Assert.Empty(_budget.Select(_reader, Now, [original with { Required = false }]));
        ContextCandidate current = original with { Revision = memory.Resolve(_reader, Now)! };
        memory.Forget(_reader.OwnerId, current.Revision.RevisionId);
        Expect(AssistantError.ContextUnavailable, () => _budget.Select(_reader, Now, [current]));
    }

    [Fact]
    public void Select_MixesConversationAndMemoryAndRechecksBoth()
    {
        Conversation conversation = new Conversation(Guid.CreateVersion7(), _reader.OwnerId, 1, TimeSpan.FromHours(1));
        conversation.Append(conversation.Id, Guid.CreateVersion7(), Policy(), ContextKind.OwnerTurn, Guid.CreateVersion7(), Now);
        Message turn = Assert.Single(conversation.Recent(_reader, Now));
        ContextCandidate recent = new ContextCandidate(turn, turn.Resolve(_reader, Now)!, 40, false);
        ContextCandidate memory = Candidate(20);
        Assert.Equal([recent.Revision, memory.Revision], _budget.Select(_reader, Now, [recent, memory]));
        conversation.Close();
        Assert.Equal(memory.Revision, Assert.Single(_budget.Select(_reader, Now, [recent, memory])));
    }

    private DisclosurePolicy Policy() => new DisclosurePolicy(_reader.OwnerId, [_reader]);

    private ContextCandidate Candidate(int tokens, bool required = false)
    {
        MemoryItem item = new MemoryItem(Guid.CreateVersion7(), Policy(), ContextKind.Preference,
            Guid.CreateVersion7(), Guid.CreateVersion7(), Now, Now.AddDays(1));
        item.Confirm(_reader.OwnerId, item.RevisionId!.Value, Now);
        return new ContextCandidate(item, item.Resolve(_reader, Now)!, tokens, required);
    }
}
