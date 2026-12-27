using Assistant.Domain.Assistants;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;
using Assistant.Infrastructure.Database;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;
using static Assistant.Infrastructure.Database.AssistantDbContext;

namespace Assistant.Infrastructure.Repositories;

public sealed class PostgresAssistantRepository(AssistantDbContext db) : IAssistantRepository
{
    public Task<PersonalAssistant> GetAsync(Guid assistantId, CancellationToken cancellationToken) =>
        db.RunAsync(async () => await ReadAsync(await FindAsync(assistantId, false, cancellationToken), cancellationToken),
            false, cancellationToken);

    public Task<IReadOnlyList<PersonalAssistant>> ListAsync(CancellationToken cancellationToken) =>
        db.RunAsync<IReadOnlyList<PersonalAssistant>>(async () =>
        {
            List<PersonalAssistant> assistants = [];
            foreach (AssistantRow row in await db.Assistants.AsNoTracking().OrderBy(a => a.Id).ToListAsync(cancellationToken))
            {
                assistants.Add(await ReadAsync(row, cancellationToken));
            }

            return assistants.AsReadOnly();
        }, false, cancellationToken);

    public Task AddAsync(PersonalAssistant assistant, CancellationToken cancellationToken) =>
        db.WriteAsync(() =>
        {
            db.Assistants.Add(new AssistantRow(assistant.Id, assistant.Name, assistant.Instructions));
            db.Tools.AddRange(assistant.Tools.Select(tool => new ToolRow(assistant.Id, tool)));
            db.Append("AssistantId", assistant.Id, assistant.Memories);
            foreach (Conversation conversation in assistant.Conversations)
            {
                db.Conversations.Add(new ConversationRow(conversation.Id, assistant.Id));
                db.Append("ConversationId", conversation.Id, conversation.Messages);
            }

            return Task.CompletedTask;
        }, cancellationToken);

    public Task UpdateAsync(Guid assistantId, string name, string instructions, IReadOnlyList<string> tools,
        CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            PersonalAssistant updated = new PersonalAssistant(name, instructions, tools);
            await FindAsync(assistantId, true, cancellationToken);
            await db.Assistants.Where(a => a.Id == assistantId).ExecuteUpdateAsync(setters => setters
                .SetProperty(a => a.Name, name).SetProperty(a => a.Instructions, instructions), cancellationToken);
            await db.Tools.Where(t => t.AssistantId == assistantId).ExecuteDeleteAsync(cancellationToken);
            db.Tools.AddRange(updated.Tools.Select(tool => new ToolRow(assistantId, tool)));
        }, cancellationToken);

    public Task DeleteAsync(Guid assistantId, CancellationToken cancellationToken) =>
        db.WriteAsync(() => db.Assistants.Where(a => a.Id == assistantId).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    public Task<Conversation> GetConversationAsync(Guid assistantId, Guid conversationId, CancellationToken cancellationToken) =>
        db.RunAsync(async () =>
        {
            if (!await db.Conversations.AnyAsync(c => c.Id == conversationId && c.AssistantId == assistantId, cancellationToken))
            {
                throw new RunnerException(RunnerException.ConversationDenied);
            }

            return await ReadConversationAsync(conversationId, cancellationToken);
        }, false, cancellationToken);

    public Task SaveConversationAsync(Guid assistantId, Conversation conversation, CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            await FindAsync(assistantId, true, cancellationToken);
            ConversationRow? row = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == conversation.Id, cancellationToken);
            if (row is null)
            {
                db.Conversations.Add(new ConversationRow(conversation.Id, assistantId));
            }
            else if (row.AssistantId != assistantId)
            {
                throw new RunnerException(RunnerException.ConversationDenied);
            }

            Guid[] existing = await db.Children<Message>("ConversationId", conversation.Id).Select(m => m.Id).ToArrayAsync(cancellationToken);
            Message[] messages = conversation.Messages.ToArray();
            if (!existing.SequenceEqual(messages.Take(existing.Length).Select(m => m.Id)))
            {
                throw new InvalidOperationException("Reload the conversation before appending messages.");
            }

            db.Append("ConversationId", conversation.Id, messages, existing.Length);
        }, cancellationToken);

    public Task SaveMemoriesAsync(Guid assistantId, IReadOnlyList<MemoryItem> reviewed, IReadOnlyList<MemoryItem> replacement,
        CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            AssistantRow row = await FindAsync(assistantId, true, cancellationToken);
            MemoryItem[] current = await db.Children<MemoryItem>("AssistantId", assistantId).ToArrayAsync(cancellationToken);
            PersonalAssistant assistant = PersonalAssistant.Restore(row.Id, row.Name, row.Instructions, [], current, []);
            // PostgreSQL timestamps retain microseconds, while incoming timestamps can have a seventh fractional digit
            if (current.Length != reviewed.Count || current.Where((item, index) => item.Id != reviewed[index].Id
                || item.Content != reviewed[index].Content || item.CreatedAt != StoredInstant(reviewed[index].CreatedAt)).Any())
            {
                throw new AgentException(AgentException.MemoriesChanged);
            }

            assistant.ApplyMemories(current, replacement);
            await db.Set<MemoryItem>().Where(m => EF.Property<Guid>(m, "AssistantId") == assistantId).ExecuteDeleteAsync(cancellationToken);
            db.Append("AssistantId", assistantId, assistant.Memories);
        }, cancellationToken);

    /// <summary>Read the host selection only. Credentials never enter the database.</summary>
    public Task<(string Provider, string Model)> GetLlmAsync(Guid assistantId, CancellationToken cancellationToken) =>
        db.RunAsync(async () =>
        {
            (string? provider, string? model) = await db.Assistants.Where(a => a.Id == assistantId)
                .Select(a => new ValueTuple<string?, string?>(EF.Property<string?>(a, "Provider"), EF.Property<string?>(a, "Model")))
                .SingleOrDefaultAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(model))
            {
                throw new InfrastructureException(InfrastructureException.InvalidLlmConfiguration);
            }

            return (provider, model);
        }, false, cancellationToken);

    public Task ConfigureLlmAsync(Guid assistantId, string provider, string model, CancellationToken cancellationToken) =>
        db.WriteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(model))
            {
                throw new InfrastructureException(InfrastructureException.InvalidLlmConfiguration);
            }

            int count = await db.Assistants.Where(a => a.Id == assistantId).ExecuteUpdateAsync(setters => setters
                .SetProperty(a => EF.Property<string>(a, "Provider"), provider)
                .SetProperty(a => EF.Property<string>(a, "Model"), model), cancellationToken);
            if (count == 0)
            {
                throw new AgentException(AgentException.InvalidAssistant);
            }
        }, cancellationToken);

    private async Task<AssistantRow> FindAsync(Guid id, bool forUpdate, CancellationToken cancellationToken)
    {
        IQueryable<AssistantRow> query = forUpdate
            ? db.Assistants.FromSql($"SELECT * FROM assistants WHERE id = {id} FOR UPDATE")
            : db.Assistants.Where(a => a.Id == id);
        return await query.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new AgentException(AgentException.InvalidAssistant);
    }

    private async Task<PersonalAssistant> ReadAsync(AssistantRow row, CancellationToken cancellationToken)
    {
        string[] tools = await db.Tools.Where(t => t.AssistantId == row.Id).OrderBy(t => t.Operation)
            .Select(t => t.Operation).ToArrayAsync(cancellationToken);
        MemoryItem[] memories = await db.Children<MemoryItem>("AssistantId", row.Id).ToArrayAsync(cancellationToken);
        Guid[] ids = await db.Conversations.Where(c => c.AssistantId == row.Id).OrderBy(c => c.Id).Select(c => c.Id).ToArrayAsync(cancellationToken);
        List<Conversation> chats = [];
        foreach (Guid id in ids)
        {
            chats.Add(await ReadConversationAsync(id, cancellationToken));
        }

        return PersonalAssistant.Restore(row.Id, row.Name, row.Instructions, tools, memories, chats);
    }

    private async Task<Conversation> ReadConversationAsync(Guid id, CancellationToken cancellationToken) =>
        Conversation.Restore(id, await db.Children<Message>("ConversationId", id).ToArrayAsync(cancellationToken));
}
