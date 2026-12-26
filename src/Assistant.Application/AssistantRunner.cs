using Assistant.Application.Ports;
using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Replies;
using Assistant.Domain.Execution;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Application;

/// <summary>Answer one question, keeping tool exchanges local to this turn.</summary>
public sealed class AssistantRunner
{
    private readonly ILlmProvider _provider;
    private readonly TaskRunner _runner;
    private readonly int _maxRounds;

    public AssistantRunner(ILlmProvider provider, TaskRunner runner, int maxRounds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRounds);
        _provider = provider;
        _runner = runner;
        _maxRounds = maxRounds;
    }

    public async Task<IReadOnlyList<AgentReply>> RunAsync(PersonalAssistant assistant, Conversation conversation,
        string message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(conversation);
        cancellationToken.ThrowIfCancellationRequested();
        if (!assistant.Conversations.Contains(conversation))
        {
            throw new RunnerException(RunnerException.ConversationDenied);
        }

        conversation.Append(MessageActor.User, message, DateTimeOffset.UtcNow);
        AgentContext context = new AgentContext(assistant.Instructions, assistant.Memories,
            Array.AsReadOnly(conversation.Messages.ToArray()), assistant.Tools);
        List<AgentReply> history = [];
        HashSet<Guid> replyIds = [];
        HashSet<Guid> taskIds = [];
        for (int round = 1; ; round++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<AgentReply> reply = await _provider.GenerateAsync(context,
                Array.AsReadOnly(history.ToArray()), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            AgentReply[] blocks = reply?.ToArray() ?? [];
            ExecutionTask[] tasks = Validate(blocks, replyIds, taskIds);
            if (tasks.Length == 0)
            {
                TextBlock[] texts = blocks.OfType<TextBlock>().ToArray();
                foreach (TextBlock text in texts)
                {
                    conversation.Append(MessageActor.Bot, text.Content, DateTimeOffset.UtcNow);
                }

                return Array.AsReadOnly(texts);
            }

            if (round == _maxRounds)
            {
                throw new RunnerException(RunnerException.RoundLimit);
            }

            Dictionary<Guid, int> errors = [];
            IReadOnlyList<ToolResult> results = await _runner.RunAsync(assistant, tasks, errors.Add, cancellationToken);
            Dictionary<Guid, ToolResult> byTask = results.ToDictionary(result => result.TaskId);
            foreach (AgentReply block in blocks)
            {
                if (block is ToolCallBlock call)
                {
                    history.Add(errors.TryGetValue(call.Task.Id, out int code)
                        ? call.WithError(code)
                        : call.WithResult(byTask[call.Task.Id]));
                }
                else
                {
                    history.Add(block);
                }
            }
        }
    }

    private static ExecutionTask[] Validate(AgentReply[] blocks, HashSet<Guid> replyIds, HashSet<Guid> taskIds)
    {
        if (blocks.Length == 0 || blocks[0] is null || blocks[0].Id.Version != 7 || !replyIds.Add(blocks[0].Id))
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }

        List<ExecutionTask> tasks = [];
        bool hasText = false;
        foreach (AgentReply block in blocks)
        {
            if (block?.Id != blocks[0].Id)
            {
                throw new RunnerException(RunnerException.InvalidReply);
            }

            switch (block)
            {
                case TextBlock text when !string.IsNullOrWhiteSpace(text.Content):
                    hasText = true;
                    break;
                case ThinkingBlock summary when !string.IsNullOrWhiteSpace(summary.Content):
                    break;
                case ToolCallBlock { Task: not null, Result: null, ErrorCode: null } call when taskIds.Add(call.Task.Id):
                    tasks.Add(call.Task);
                    break;
                default:
                    throw new RunnerException(RunnerException.InvalidReply);
            }
        }

        if (!hasText && tasks.Count == 0)
        {
            throw new RunnerException(RunnerException.InvalidReply);
        }

        return tasks.ToArray();
    }
}
