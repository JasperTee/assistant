using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Application.Ports;

public interface IAssistantRepository
{
    Task<PersonalAssistant> GetAsync(Guid assistantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PersonalAssistant>> ListAsync(CancellationToken cancellationToken);
    Task AddAsync(PersonalAssistant assistant, CancellationToken cancellationToken);
    Task UpdateAsync(Guid assistantId, string name, string instructions, IReadOnlyList<string> tools, CancellationToken cancellationToken);
    Task DeleteAsync(Guid assistantId, CancellationToken cancellationToken);
    Task<Conversation> GetConversationAsync(Guid assistantId, Guid conversationId, CancellationToken cancellationToken);
    Task SaveConversationAsync(Guid assistantId, Conversation conversation, CancellationToken cancellationToken);
    Task SaveMemoriesAsync(Guid assistantId, IReadOnlyList<MemoryItem> reviewed, IReadOnlyList<MemoryItem> replacement,
        CancellationToken cancellationToken);
}
