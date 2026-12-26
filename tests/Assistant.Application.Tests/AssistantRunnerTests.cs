using Assistant.Application.Ports;
using Assistant.Domain.Assistants.Context;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;
using Assistant.Domain.Assistants.Replies;
using Assistant.Domain.Execution;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Application.Tests;

public class AssistantRunnerTests
{
    private readonly PersonalAssistant _assistant = new PersonalAssistant("Home", "Read.", [TaskRunnerTests.Read]);
    private readonly TaskRunnerTests.Tools _tools = new TaskRunnerTests.Tools();

    private AssistantRunner CreateRunner(ILlmProvider provider, int maxRounds = 4) =>
        new AssistantRunner(provider, new TaskRunner(_tools, new TaskRunnerTests.Store()), maxRounds);

    private static AgentReply[] Calls(params ExecutionTask[] tasks)
    {
        Guid id = Guid.CreateVersion7();
        return tasks.Select(task => (AgentReply)new ToolCallBlock(id, task)).ToArray();
    }

    private static AgentReply[] Answer(string content) => [new TextBlock(Guid.CreateVersion7(), content)];

    [Fact]
    public async Task RunAsync_SeveralReplies_PreservesOrderAndMatchesEachTask()
    {
        Conversation conversation = _assistant.AddConversation();
        MemoryItem memory = new MemoryItem("Be brief.", DateTimeOffset.UtcNow);
        _assistant.ApplyMemories([], [memory]);
        ExecutionTask first = TaskRunnerTests.Invoice("A01");
        ExecutionTask second = TaskRunnerTests.Invoice("A02");
        ExecutionTask third = TaskRunnerTests.Invoice("A03");
        Guid id = Guid.CreateVersion7();
        AgentReply[] start = [new ThinkingBlock(id, "Summary."), new TextBlock(id, "Checking."),
            new ToolCallBlock(id, first), new ToolCallBlock(id, second)];
        AgentReply[] next = Calls(third);
        Provider provider = new Provider(start, next, Answer("Done."));

        IReadOnlyList<AgentReply> answer = await CreateRunner(provider).RunAsync(_assistant, conversation, "Compare.", CancellationToken.None);

        Assert.Equal("Done.", Assert.IsType<TextBlock>(Assert.Single(answer)).Content);
        Assert.Equal([first.Id, second.Id, third.Id], _tools.Calls);
        Assert.Equal(3, provider.Contexts.Count);
        AgentContext initial = provider.Contexts[0];
        Assert.Equal("Compare.", Assert.Single(initial.Messages).Content);
        Assert.Equal("Read.", initial.Instructions);
        Assert.Same(memory, Assert.Single(initial.Memories));
        Assert.Equal(TaskRunnerTests.Read, Assert.Single(initial.Tools));
        Assert.Empty(provider.History[0]);
        Assert.Equal(4, provider.History[1].Count);
        IReadOnlyList<AgentReply> history = provider.History[2];
        Assert.Equal([id, id, id, id, next[0].Id], history.Select(block => block.Id));
        Assert.Equal("Summary.", Assert.IsType<ThinkingBlock>(history[0]).Content);
        Assert.Equal("Checking.", Assert.IsType<TextBlock>(history[1]).Content);
        Assert.Equal(new ToolResult(first.Id, "A01"), Assert.IsType<ToolCallBlock>(history[2]).Result);
        Assert.Equal(new ToolResult(second.Id, "A02"), Assert.IsType<ToolCallBlock>(history[3]).Result);
        Assert.Equal(new ToolResult(third.Id, "A03"), Assert.IsType<ToolCallBlock>(history[4]).Result);
        Assert.Null(Assert.IsType<ToolCallBlock>(start[2]).Result);
        Assert.Throws<NotSupportedException>(() => ((IList<AgentReply>)history).Clear());
        Assert.Equal([MessageActor.User, MessageActor.Bot], conversation.Messages.Select(message => message.Actor));
        Assert.Equal("Done.", conversation.Messages[^1].Content);
    }

    [Fact]
    public async Task RunAsync_FinalText_ReturnsOnlyTextAndKeepsOtherConversationsPrivate()
    {
        _assistant.AddConversation().Append(MessageActor.User, "Other.", DateTimeOffset.UtcNow);
        Conversation conversation = _assistant.AddConversation();
        Guid id = Guid.CreateVersion7();
        AgentReply[] blocks = [new ThinkingBlock(id, "Summary."), new TextBlock(id, "One."), new TextBlock(id, "Two.")];
        Provider provider = new Provider(blocks);

        IReadOnlyList<AgentReply> result = await CreateRunner(provider).RunAsync(_assistant, conversation, "Read.", CancellationToken.None);
        blocks[1] = new TextBlock(id, "Changed.");

        Assert.Equal(["One.", "Two."], result.Select(block => Assert.IsType<TextBlock>(block).Content));
        Assert.Equal(["Read.", "One.", "Two."], conversation.Messages.Select(message => message.Content));
        Assert.Equal("Read.", Assert.Single(Assert.Single(provider.Contexts).Messages).Content);
        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task RunAsync_NewQuestion_DiscardsPreviousToolExchanges()
    {
        Provider provider = new Provider(Calls(TaskRunnerTests.Invoice("A01")), Answer("Done."), Answer("Yes."));
        AssistantRunner runner = CreateRunner(provider);
        Conversation conversation = _assistant.AddConversation();

        await runner.RunAsync(_assistant, conversation, "Read.", CancellationToken.None);
        await runner.RunAsync(_assistant, conversation, "Finished?", CancellationToken.None);

        Assert.Single(provider.History[1]);
        Assert.Empty(provider.History[2]);
        Assert.Equal(["Read.", "Done.", "Finished?"], provider.Contexts[2].Messages.Select(message => message.Content));
        Assert.Single(_tools.Calls);
    }

    [Fact]
    public async Task RunAsync_ForeignConversation_RejectsBeforeWritingOrCallingProvider()
    {
        Conversation other = new PersonalAssistant("Other", "", []).AddConversation();
        Provider provider = new Provider();

        await Expect.RuleAsync<RunnerException>(RunnerException.ConversationDenied, () => CreateRunner(provider).RunAsync(_assistant, other, "Read.", CancellationToken.None));

        Assert.Empty(other.Messages);
        Assert.Empty(provider.Contexts);
    }

    [Fact]
    public async Task RunAsync_InvalidReplies_RejectsWholeReplyBeforeDispatch()
    {
        Guid id = Guid.CreateVersion7();
        ExecutionTask task = TaskRunnerTests.Invoice("A01");
        AgentReply call = new ToolCallBlock(id, task);
        AgentReply[][] invalid =
        [
            [],
            [null!],
            [new ThinkingBlock(id, "Summary.")],
            [new TextBlock(Guid.Empty, "Invalid.")],
            [call, new TextBlock(id, " ")],
            [call, new ThinkingBlock(id, "")],
            [call, new TextBlock(Guid.CreateVersion7(), "Mixed.")],
            [call, new ToolCallBlock(id, task)],
            [((ToolCallBlock)call).WithResult(new ToolResult(task.Id, "Untrusted."))],
            [((ToolCallBlock)call).WithError(311)],
        ];

        foreach (AgentReply[] reply in invalid)
        {
            AssistantRunner runner = CreateRunner(new Provider(reply));
            await Expect.RuleAsync<RunnerException>(RunnerException.InvalidReply, () =>
                runner.RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));
        }

        Assert.Empty(_tools.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_ReplayedReplyOrTask_StopsBeforeSecondDispatch(bool repeatReply)
    {
        ExecutionTask first = TaskRunnerTests.Invoice("A01");
        AgentReply[] start = Calls(first);
        Guid id = repeatReply ? start[0].Id : Guid.CreateVersion7();
        AgentReply[] next = [new ToolCallBlock(id, repeatReply ? TaskRunnerTests.Invoice("A02") : first)];
        Provider provider = new Provider(start, next);

        await Expect.RuleAsync<RunnerException>(RunnerException.InvalidReply, () =>
            CreateRunner(provider).RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));

        Assert.Equal(first.Id, Assert.Single(_tools.Calls));
    }

    [Fact]
    public async Task RunAsync_BusinessErrorBetweenReads_PreservesBothSuccessesAndDoesNotRetry()
    {
        ExecutionTask first = TaskRunnerTests.Invoice("A01");
        ExecutionTask failed = TaskRunnerTests.Invoice("A02");
        ExecutionTask last = TaskRunnerTests.Invoice("A03");
        _tools.Failures[failed.Id] = new ToolException("housing", 311, "Duplicate charge type.");
        Provider provider = new Provider(Calls(first, failed, last), Answer("Two available."));
        Conversation conversation = _assistant.AddConversation();

        await CreateRunner(provider).RunAsync(_assistant, conversation, "Read.", CancellationToken.None);

        Assert.Equal([first.Id, failed.Id, last.Id], _tools.Calls);
        Assert.Equal(2, provider.Contexts.Count);
        IReadOnlyList<AgentReply> history = provider.History[1];
        Assert.Equal(new ToolResult(first.Id, "A01"), Assert.IsType<ToolCallBlock>(history[0]).Result);
        Assert.Same(failed, Assert.IsType<ToolCallBlock>(history[1]).Task);
        Assert.Equal(311, Assert.IsType<ToolCallBlock>(history[1]).ErrorCode);
        Assert.Null(Assert.IsType<ToolCallBlock>(history[1]).Result);
        Assert.Equal(new ToolResult(last.Id, "A03"), Assert.IsType<ToolCallBlock>(history[2]).Result);
        Assert.Equal(["Read.", "Two available."], conversation.Messages.Select(message => message.Content));
    }

    [Fact]
    public async Task RunAsync_SameOperationAfterBusinessError_KeepsErrorInOriginalReply()
    {
        ExecutionTask failed = TaskRunnerTests.Invoice("A01");
        _tools.Failures[failed.Id] = new ToolException("housing", 311, "Duplicate charge type.");
        Provider provider = new Provider(Calls(failed), Calls(TaskRunnerTests.Invoice("A02")), Answer("Done."));

        await CreateRunner(provider).RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None);

        IReadOnlyList<AgentReply> history = provider.History[^1];
        Assert.Null(Assert.IsType<ToolCallBlock>(history[0]).Result);
        Assert.Equal(311, Assert.IsType<ToolCallBlock>(history[0]).ErrorCode);
        Assert.Equal("A02", Assert.IsType<ToolCallBlock>(history[1]).Result!.Content);
        Assert.Null(Assert.IsType<ToolCallBlock>(history[1]).ErrorCode);
        Assert.Equal(2, _tools.Calls.Count);
    }

    [Fact]
    public async Task RunAsync_LocalDenialDuringInvocation_StopsEvenWhenTheCodeMatchesAServiceRule()
    {
        ExecutionTask first = TaskRunnerTests.Invoice("A01");
        _tools.Failures[first.Id] = new RunnerException(RunnerException.ToolDenied);
        Provider provider = new Provider(Calls(first, TaskRunnerTests.Invoice("A02")), Answer("Unexpected."));

        await Expect.RuleAsync<RunnerException>(RunnerException.ToolDenied, () =>
            CreateRunner(provider).RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));

        Assert.Equal(first.Id, Assert.Single(_tools.Calls));
        Assert.Single(provider.Contexts);
    }

    [Fact]
    public async Task RunAsync_DomainErrorDuringInvocation_StopsWithoutReportingAToolRejection()
    {
        ExecutionTask first = TaskRunnerTests.Invoice("A01");
        _tools.Failures[first.Id] = new ExecutionException(ExecutionException.InvalidArguments);
        Provider provider = new Provider(Calls(first, TaskRunnerTests.Invoice("A02")), Answer("Unexpected."));

        await Expect.RuleAsync<ExecutionException>(ExecutionException.InvalidArguments, () =>
            CreateRunner(provider).RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));

        Assert.Equal(first.Id, Assert.Single(_tools.Calls));
        Assert.Single(provider.Contexts);
    }

    [Fact]
    public async Task RunAsync_UncertainOutcome_StopsBeforeNextCallOrModelRequest()
    {
        ExecutionTask failed = TaskRunnerTests.Invoice("A01");
        _tools.Failures[failed.Id] = new TimeoutException();
        Provider provider = new Provider(Calls(failed, TaskRunnerTests.Invoice("A02")));

        await Assert.ThrowsAsync<TimeoutException>(() =>
            CreateRunner(provider).RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));

        Assert.Single(provider.Contexts);
        Assert.Equal(failed.Id, Assert.Single(_tools.Calls));
    }

    [Fact]
    public async Task RunAsync_UnlistedToolAfterValidCall_RejectsBeforeDispatch()
    {
        Provider provider = new Provider(Calls(TaskRunnerTests.Invoice("A01"), new ExecutionTask("other.read")));

        await Expect.RuleAsync<RunnerException>(RunnerException.ToolDenied, () =>
            CreateRunner(provider).RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));

        Assert.Empty(_tools.Calls);
        Assert.Single(provider.Contexts);
    }

    [Fact]
    public async Task RunAsync_FinalRoundRequestsMoreTools_StopsBeforeAnotherDispatch()
    {
        Provider provider = new Provider(Calls(TaskRunnerTests.Invoice("A01")), Calls(TaskRunnerTests.Invoice("A02")));
        AssistantRunner runner = CreateRunner(provider, maxRounds: 2);

        await Expect.RuleAsync<RunnerException>(RunnerException.RoundLimit, () =>
            runner.RunAsync(_assistant, _assistant.AddConversation(), "Read.", CancellationToken.None));

        Assert.Equal(2, provider.Contexts.Count);
        Assert.Single(_tools.Calls);
    }

    [Fact]
    public async Task RunAsync_Cancelled_DoesNotStartConversationTurn()
    {
        Conversation conversation = _assistant.AddConversation();
        Provider provider = new Provider();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateRunner(provider).RunAsync(_assistant, conversation, "Read.", new CancellationToken(true)));

        Assert.Empty(conversation.Messages);
        Assert.Empty(provider.Contexts);
    }

    private sealed class Provider(params AgentReply[][] replies) : ILlmProvider
    {
        public List<AgentContext> Contexts { get; } = [];
        public List<IReadOnlyList<AgentReply>> History { get; } = [];

        public Task<IReadOnlyList<AgentReply>> GenerateAsync(AgentContext context, IReadOnlyList<AgentReply> repliesSoFar,
            CancellationToken cancellationToken)
        {
            Contexts.Add(context);
            History.Add(repliesSoFar);
            return Task.FromResult<IReadOnlyList<AgentReply>>(replies[Contexts.Count - 1]);
        }
    }
}
