using Assistant.Domain.Assistants;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Infrastructure.Tests;

[Collection(nameof(PostgresFixture))]
public class PostgresAssistantRepositoryTests(PostgresFixture fixture)
{
    private static readonly string[] Messages = ["First", "Second"];

    private static readonly string[] Memories = ["One", "Two"];

    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task GetAsync_SavedAssistant_PreservesIdentityOrderAndIndependentModelSelection()
    {
        await using AssistantDbContext db = fixture.Open();
        PostgresAssistantRepository store = new PostgresAssistantRepository(db);
        PersonalAssistant assistant = new PersonalAssistant("Test", "Read.", ["housing.invoice.get", "other.read"]);
        Conversation chat = assistant.AddConversation();
        Message question = chat.Append(MessageActor.User, "First", Now);
        chat.Append(MessageActor.Bot, "Second", Now);
        MemoryItem first = new MemoryItem("One", Now);
        assistant.ApplyMemories([], [first, new MemoryItem("Two", Now)]);

        await store.AddAsync(assistant, default);
        InfrastructureException missing = await Assert.ThrowsAsync<InfrastructureException>(() => store.GetLlmAsync(assistant.Id, default));
        Assert.Same(InfrastructureException.InvalidLlmConfiguration, missing.Error);
        await store.ConfigureLlmAsync(assistant.Id, "OpenAI", "model-a", default);
        await using AssistantDbContext other = fixture.Open();
        PostgresAssistantRepository reader = new PostgresAssistantRepository(other);
        PersonalAssistant read = await reader.GetAsync(assistant.Id, default);
        Conversation conversation = Assert.Single(read.Conversations);

        Assert.Equal(assistant.Id, read.Id);
        Assert.Equal(assistant.Tools.Order(), read.Tools.Order());
        Assert.Equal(first.Id, read.Memories[0].Id);
        Assert.Equal(Memories, read.Memories.Select(m => m.Content));
        Assert.Equal(chat.Id, conversation.Id);
        Assert.Equal(question.Id, conversation.Messages[0].Id);
        Assert.Equal(Messages, conversation.Messages.Select(m => m.Content));
        Assert.Equal(("OpenAI", "model-a"), await reader.GetLlmAsync(assistant.Id, default));
        await reader.UpdateAsync(read.Id, "Updated", "New.", ["other.read"], default);
        Assert.Equal(("OpenAI", "model-a"), await reader.GetLlmAsync(assistant.Id, default));
        Assert.Equal("other.read", Assert.Single((await reader.GetAsync(read.Id, default)).Tools));
        Assert.Contains(await reader.ListAsync(default), a => a.Id == read.Id && a.Name == "Updated");
        await reader.DeleteAsync(read.Id, default);
        Assert.DoesNotContain(await reader.ListAsync(default), a => a.Id == read.Id);
    }

    [Fact]
    public async Task SaveMemoriesAsync_StaleReview_RejectsLostUpdateAndKeepsRevisedIdentity()
    {
        await using AssistantDbContext db = fixture.Open();
        PostgresAssistantRepository store = new PostgresAssistantRepository(db);
        PersonalAssistant assistant = new PersonalAssistant("Memory", "", []);
        await store.AddAsync(assistant, default);
        MemoryItem memory = new MemoryItem("Short", Now);
        await store.SaveMemoriesAsync(assistant.Id, [], [memory], default);
        IReadOnlyList<MemoryItem> reviewed = (await store.GetAsync(assistant.Id, default)).Memories;

        await store.SaveMemoriesAsync(assistant.Id, reviewed, [reviewed[0].Revise("Detailed")], default);
        AgentException error = await Assert.ThrowsAsync<AgentException>(() =>
            store.SaveMemoriesAsync(assistant.Id, reviewed, [], default));

        Assert.Same(AgentException.MemoriesChanged, error.Error);
        MemoryItem saved = Assert.Single((await store.GetAsync(assistant.Id, default)).Memories);
        Assert.Equal(memory.Id, saved.Id);
        Assert.Equal("Detailed", saved.Content);
    }

    [Fact]
    public async Task SaveConversationAsync_AppendOnly_RejectsWrongAssistantAndStaleHistory()
    {
        await using AssistantDbContext db = fixture.Open();
        PostgresAssistantRepository store = new PostgresAssistantRepository(db);
        PersonalAssistant assistant = new PersonalAssistant("Chat", "", []);
        PersonalAssistant other = new PersonalAssistant("Other", "", []);
        await store.AddAsync(assistant, default);
        await store.AddAsync(other, default);
        Conversation chat = assistant.AddConversation();
        chat.Append(MessageActor.User, "Read", Now);
        await store.SaveConversationAsync(assistant.Id, chat, default);
        Conversation stale = await store.GetConversationAsync(assistant.Id, chat.Id, default);

        chat.Append(MessageActor.Bot, "Done", Now);
        await store.SaveConversationAsync(assistant.Id, chat, default);
        await store.SaveConversationAsync(assistant.Id, chat, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveConversationAsync(assistant.Id, stale, default));
        RunnerException denied = await Assert.ThrowsAsync<RunnerException>(() => store.SaveConversationAsync(other.Id, chat, default));

        Assert.Same(RunnerException.ConversationDenied, denied.Error);
        Assert.Equal(2, (await store.GetConversationAsync(assistant.Id, chat.Id, default)).Messages.Count);
        await Assert.ThrowsAsync<RunnerException>(() => store.GetConversationAsync(other.Id, chat.Id, default));
    }

    [Fact]
    public async Task SaveMemoriesAsync_LongFact_RoundTripsWithoutAnIndexSizeLimit()
    {
        await using AssistantDbContext db = fixture.Open();
        PostgresAssistantRepository store = new PostgresAssistantRepository(db);
        PersonalAssistant assistant = new PersonalAssistant("Long", "", []);
        string text = string.Join(" ", Enumerable.Range(0, 2000));
        await store.AddAsync(assistant, default);

        await store.SaveMemoriesAsync(assistant.Id, [], [new MemoryItem(text, Now)], default);

        Assert.Equal(text, Assert.Single((await store.GetAsync(assistant.Id, default)).Memories).Content);
    }

    [Fact]
    public async Task RunAsync_StoredAssistant_RoutesOpenAiToolCallAndPersistsOnlyFinalReply()
    {
        await using AssistantDbContext db = fixture.Open();
        PostgresAssistantRepository store = new PostgresAssistantRepository(db);
        PersonalAssistant saved = new PersonalAssistant("Assistant", "Read.", [FakeHttp.Operation]);
        saved.AddConversation();
        await store.AddAsync(saved, default);
        await store.ConfigureLlmAsync(saved.Id, "OpenAI", "test-model", default);
        PersonalAssistant assistant = await store.GetAsync(saved.Id, default);
        (string provider, string model) = await store.GetLlmAsync(assistant.Id, default);
        Assert.Equal("OpenAI", provider);
        Conversation conversation = Assert.Single(assistant.Conversations);
        using FakeHttp server = FakeHttp.Server("""{"content":[],"structuredContent":""" + FakeHttp.Invoice + "}");
        using HttpClient transport = new HttpClient(server);
        await using McpToolCatalog catalog = FakeHttp.Catalog(transport);
        await catalog.LoadAsync(default);
        McpToolClient tools = new McpToolClient(catalog, (id, _) => id == assistant.Id);
        using FakeHttp modelHttp = new FakeHttp(
            """{"output":[{"type":"function_call","call_id":"lookup","name":"housing_invoice_get","arguments":"{\"number\":\"A01\"}"}]}""",
            """{"output":[{"type":"message","content":[{"type":"output_text","text":"Lookup complete."}]}]}""");
        using HttpClient client = new HttpClient(modelHttp);
        ILlmProvider llm = new OpenAiLlmProvider(client, model, "fixture", catalog);
        AssistantRunner runner = new AssistantRunner(llm, new TaskRunner(tools, new PostgresScheduleRepository(db)), 3);

        await runner.RunAsync(assistant, conversation, "Look up the invoice.", default);
        await store.SaveConversationAsync(assistant.Id, conversation, default);

        Assert.Equal("test-model", modelHttp.Requests[0]["model"]!.GetValue<string>());
        Assert.Contains("100", modelHttp.Requests[1]["input"]!.AsArray().Last()!["output"]!.GetValue<string>());
        Conversation restored = await store.GetConversationAsync(assistant.Id, conversation.Id, default);
        Assert.Equal(2, restored.Messages.Count);
        Assert.Equal("Lookup complete.", restored.Messages[1].Content);
    }
}
