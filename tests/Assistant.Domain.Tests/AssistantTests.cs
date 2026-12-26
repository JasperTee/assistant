using Assistant.Domain.Assistants;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;

namespace Assistant.Domain.Tests;

using PersonalAssistant = Assistants.Assistant;

public class AssistantTests
{
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Create_ExplicitTools_CopiesAllowedNamesAndKeepsConversationsSeparate()
    {
        string[] tools = ["housing.invoice.get"];
        PersonalAssistant assistant = new PersonalAssistant("Home", "Summarize invoices.", tools);
        tools[0] = "housing.invoice.issue";

        Conversation first = assistant.AddConversation();
        Conversation second = assistant.AddConversation();
        Message message = first.Append(MessageActor.User, "Show invoices.", Now);

        Assert.Equal(7, assistant.Id.Version);
        Assert.Equal("Home", assistant.Name);
        Assert.Equal("Summarize invoices.", assistant.Instructions);
        Assert.Equal("housing.invoice.get", Assert.Single(assistant.Tools));
        Assert.True(assistant.CanUse("housing.invoice.get"));
        Assert.False(assistant.CanUse("housing.invoice.issue"));
        Assert.False(assistant.CanUse("other.invoice.get"));
        Assert.False(assistant.CanUse("HOUSING.invoice.get"));
        Assert.Equal([first, second], assistant.Conversations);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Same(message, Assert.Single(first.Messages));
        Assert.Empty(second.Messages);
        Assert.Throws<NotSupportedException>(() => ((IList<Conversation>)assistant.Conversations).Clear());
    }

    [Fact]
    public void Create_InvalidConfiguration_RejectsBlankNameAndInvalidTools()
    {
        Expect.Rule<AgentException>(AgentException.InvalidAssistant,
            () => _ = new PersonalAssistant(" ", "Read.", []));
        Expect.Rule<AgentException>(AgentException.InvalidTool,
            () => _ = new PersonalAssistant("Home", "Read.", [" "]));
        Expect.Rule<AgentException>(AgentException.InvalidTool,
            () => _ = new PersonalAssistant("Home", "Read.", ["housing.read", "housing.read"]));
    }

    [Fact]
    public void ApplyMemories_ReviewedChanges_CorrectsAndRemovesTogetherWithoutChangingOtherItems()
    {
        PersonalAssistant assistant = new PersonalAssistant("Home", "Help.", []);
        MemoryItem style = new MemoryItem("Prefer brief replies.", Now);
        MemoryItem code = new MemoryItem("Summarize code.", Now);
        MemoryItem language = new MemoryItem("Use English.", Now);
        assistant.ApplyMemories(assistant.Memories, [style, code, language]);
        IReadOnlyList<MemoryItem> reviewed = assistant.Memories;

        MemoryItem detailed = style.Revise("Prefer detailed replies.");
        MemoryItem[] replacement = [detailed, language];
        assistant.ApplyMemories(reviewed, replacement);
        replacement[0] = code;

        Assert.Equal([detailed, language], assistant.Memories);
        Assert.Equal([style, code, language], reviewed);
        Assert.Equal("Prefer brief replies.", style.Content);
        Assert.Equal("Prefer detailed replies.", assistant.Memories[0].Content);
        Assert.Equal(style.Id, detailed.Id);
        Assert.Equal(Now.ToUniversalTime(), detailed.CreatedAt);
        Assert.Equal(TimeSpan.Zero, detailed.CreatedAt.Offset);
        Assert.Same(language, assistant.Memories[1]);
        Assert.DoesNotContain(style.Content, style.ToString(), StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => ((IList<MemoryItem>)assistant.Memories).Clear());
    }

    [Fact]
    public void ApplyMemories_StaleReviewOrDuplicate_KeepsWholeCurrentList()
    {
        PersonalAssistant assistant = new PersonalAssistant("Home", "Help.", []);
        MemoryItem first = new MemoryItem("Use short answers.", Now);
        assistant.ApplyMemories(assistant.Memories, [first]);
        IReadOnlyList<MemoryItem> reviewed = assistant.Memories;
        MemoryItem next = first.Revise("Use detailed answers.");
        assistant.ApplyMemories(reviewed, [next]);

        Expect.Rule<AgentException>(AgentException.MemoriesChanged, () => assistant.ApplyMemories(reviewed, []));
        Expect.Rule<AgentException>(AgentException.DuplicateMemory,
            () => assistant.ApplyMemories(assistant.Memories, [first, next]));
        Expect.Rule<AgentException>(AgentException.DuplicateMemory,
            () => assistant.ApplyMemories(assistant.Memories, [next, new MemoryItem(next.Content, Now)]));

        Assert.Same(next, Assert.Single(assistant.Memories));
    }

    [Fact]
    public void Create_BlankMemory_RejectsContent()
    {
        Expect.Rule<AgentException>(AgentException.InvalidMemory, () => _ = new MemoryItem(" ", Now));
    }
}
