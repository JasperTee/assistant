using static Assistant.Domain.Tests.Scenario;

namespace Assistant.Domain.Tests;

public class ConversationTests
{
    private readonly ContextScope _reader = new ContextScope(Guid.CreateVersion7(), "assistant", "owner", "reply");
    private readonly Guid _id = Guid.CreateVersion7();

    [Theory]
    [InlineData(0, 1)]
    [InlineData(21, 24)]
    [InlineData(1, 0)]
    [InlineData(20, 25)]
    public void Create_OutsideContinuityLimits_Fails(int count, int hours)
    {
        Expect(AssistantError.InvalidContext, () =>
            _ = new Conversation(_id, _reader.OwnerId, count, TimeSpan.FromHours(hours)));
    }

    [Fact]
    public void Recent_ReturnsOnlyVisibleTurnsInOrder()
    {
        Conversation conversation = Create();
        Append(conversation, Now);
        conversation.Append(_id, Guid.CreateVersion7(), new DisclosurePolicy(_reader.OwnerId, []),
            ContextKind.OperationName, Guid.CreateVersion7(), Now);
        Append(conversation, Now.AddMinutes(1), ContextKind.AssistantTurn);

        Assert.Single(conversation.Recent(_reader, Now));
        Assert.Empty(conversation.Recent(_reader with { Purpose = "analysis" }, Now.AddMinutes(1)));
        Assert.Empty(conversation.Recent(_reader with { OwnerId = Guid.CreateVersion7() }, Now.AddMinutes(1)));
        IReadOnlyList<Message> turns = conversation.Recent(_reader, Now.AddMinutes(1));
        Assert.All(turns, turn => Assert.Equal(_id, turn.ConversationId));
        Assert.Equal([ContextKind.OwnerTurn, ContextKind.AssistantTurn],
            turns.Select(turn => turn.Resolve(_reader, Now.AddMinutes(1))!.Kind));
    }

    [Fact]
    public void Append_WrongConversationOrOwner_CannotEvictCurrentTurn()
    {
        Conversation conversation = Create(1);
        Append(conversation, Now);
        Message first = Assert.Single(conversation.Recent(_reader, Now));
        Expect(AssistantError.AccessDenied, () => conversation.Append(Guid.CreateVersion7(), Guid.CreateVersion7(),
            Policy(), ContextKind.OwnerTurn, Guid.CreateVersion7(), Now));
        Expect(AssistantError.AccessDenied, () => conversation.Append(_id, Guid.CreateVersion7(),
            new DisclosurePolicy(Guid.CreateVersion7(), []), ContextKind.OwnerTurn, Guid.CreateVersion7(), Now));
        Assert.Same(first, Assert.Single(conversation.Recent(_reader, Now)));
    }

    [Fact]
    public void Append_ReplayOutOfOrderOrMemory_DoesNotChangeWindow()
    {
        Conversation conversation = Create(1);
        Append(conversation, Now);
        Message first = Assert.Single(conversation.Recent(_reader, Now));
        Expect(AssistantError.InvalidMessage, () => conversation.Append(_id, first.Id, Policy(),
            ContextKind.AssistantTurn, Guid.CreateVersion7(), Now));
        Expect(AssistantError.InvalidMessage, () => Append(conversation, Now.AddTicks(-1)));
        Expect(AssistantError.InvalidMessage, () => Append(conversation, Now, ContextKind.Decision));
        Assert.Same(first, Assert.Single(conversation.Recent(_reader, Now)));
    }

    [Fact]
    public void Recent_AtDeadline_ExpiresOnlyOldestTurn()
    {
        Conversation conversation = Create();
        Append(conversation, Now);
        Message first = Assert.Single(conversation.Recent(_reader, Now));
        Append(conversation, Now.AddTicks(1));
        DateTimeOffset deadline = Now.AddHours(24);
        Assert.NotNull(first.Resolve(_reader, deadline.AddTicks(-1)));
        Assert.Null(first.Resolve(_reader, deadline));
        Assert.NotSame(first, Assert.Single(conversation.Recent(_reader, deadline)));
        Assert.Null(first.RevisionId);
    }

    [Fact]
    public void EvictAndClose_InvalidatePreviouslyReturnedMessages()
    {
        Conversation conversation = Create(1);
        Append(conversation, Now);
        Message first = Assert.Single(conversation.Recent(_reader, Now));
        Append(conversation, Now, ContextKind.OperationName);
        Assert.Null(first.Resolve(_reader, Now));
        Message second = Assert.Single(conversation.Recent(_reader, Now));
        conversation.Close();
        Assert.True(conversation.IsClosed);
        Assert.Empty(conversation.Recent(_reader, Now));
        Assert.Null(second.Resolve(_reader, Now));
        Expect(AssistantError.InvalidMessage, () => Append(conversation, Now));
    }

    [Fact]
    public void Append_ParallelDeliveries_OnlyOneCanAddTheSameTurn()
    {
        Conversation conversation = Create();
        Guid messageId = Guid.CreateVersion7();
        int accepted = 0;
        Parallel.For(0, 12, index =>
        {
            try
            {
                conversation.Append(_id, messageId, Policy(), ContextKind.OwnerTurn, Guid.CreateVersion7(), Now);
                Interlocked.Increment(ref accepted);
            }
            catch (AssistantException error) when (error.Error == AssistantError.InvalidMessage)
            {
                // The first delivery already claimed this message.
            }
        });
        Assert.Equal(1, accepted);
        Assert.Equal(messageId, Assert.Single(conversation.Recent(_reader, Now)).Id);
    }

    private Conversation Create(int capacity = 20) =>
        new Conversation(_id, _reader.OwnerId, capacity, TimeSpan.FromHours(24));

    private DisclosurePolicy Policy() => new DisclosurePolicy(_reader.OwnerId, [_reader]);

    private void Append(Conversation conversation, DateTimeOffset at, ContextKind kind = ContextKind.OwnerTurn) =>
        conversation.Append(_id, Guid.CreateVersion7(), Policy(), kind, Guid.CreateVersion7(), at);
}
