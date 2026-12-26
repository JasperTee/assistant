using Assistant.Domain.Assistants;
using Assistant.Domain.Assistants.Context.Conversations;

namespace Assistant.Domain.Tests;

public class MessageTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Append_UserToolAndBot_RetainsContentAndChronology()
    {
        Conversation conversation = new Conversation();

        Message user = conversation.Append(MessageActor.User, "Show the result.", Now);
        Message tool = conversation.Append(MessageActor.Tool, "Sample result", Now);
        Message bot = conversation.Append(MessageActor.Bot, "Done.", Now.AddDays(2));

        Assert.Equal([user, tool, bot], conversation.Messages);
        Assert.Equal([MessageActor.User, MessageActor.Tool, MessageActor.Bot], conversation.Messages.Select(item => item.Actor));
        Assert.Equal(3, conversation.Messages.Select(item => item.Id).Distinct().Count());
        Assert.Equal("Sample result", tool.Content);
        Assert.Equal(TimeSpan.Zero, user.CreatedAt.Offset);
        Assert.Equal(Now, user.CreatedAt);
        Assert.DoesNotContain(tool.Content, tool.ToString(), StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => ((IList<Message>)conversation.Messages).Clear());
    }

    [Fact]
    public void Append_InvalidTurn_LeavesHistoryUnchanged()
    {
        Conversation conversation = new Conversation();
        Message first = conversation.Append(MessageActor.User, "Hello", Now);

        Expect.Rule<AgentException>(AgentException.InvalidMessage,
            () => conversation.Append((MessageActor)99, "Private input", Now));
        Expect.Rule<AgentException>(AgentException.InvalidMessage,
            () => conversation.Append(MessageActor.User, " ", Now));
        Expect.Rule<AgentException>(AgentException.InvalidMessage,
            () => conversation.Append(MessageActor.User, "Earlier", Now.AddTicks(-1)));

        Assert.Same(first, Assert.Single(conversation.Messages));
    }
}
