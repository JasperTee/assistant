using Assistant.Domain.Assistants.Replies;
using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

public class AgentReplyTests
{
    [Fact]
    public void Create_OneReply_SharesItsIdWithoutPrintingContent()
    {
        Guid id = Guid.CreateVersion7();
        ExecutionTask task = new ExecutionTask("housing.invoice.get");

        AgentReply[] blocks = [new ThinkingBlock(id, "Summary."), new TextBlock(id, "Checking."), new ToolCallBlock(id, task)];

        Assert.All(blocks, block => Assert.Equal(id, block.Id));
        Assert.Equal("Summary.", Assert.IsType<ThinkingBlock>(blocks[0]).Content);
        Assert.Equal("Checking.", Assert.IsType<TextBlock>(blocks[1]).Content);
        Assert.Same(task, Assert.IsType<ToolCallBlock>(blocks[2]).Task);
        Assert.All(blocks, block => Assert.Equal(nameof(AgentReply), block.ToString()));
    }

    [Fact]
    public void WithResult_SuccessOrRejection_LeavesTheOriginalCallUntouched()
    {
        ExecutionTask task = new ExecutionTask("housing.invoice.get");
        AgentReply request = new ToolCallBlock(Guid.CreateVersion7(), task);
        ToolResult result = new ToolResult(task.Id, "A01");

        AgentReply success = ((ToolCallBlock)request).WithResult(result);
        AgentReply rejection = ((ToolCallBlock)request).WithError(311);

        Assert.Null(((ToolCallBlock)request).Result);
        Assert.Null(((ToolCallBlock)request).ErrorCode);
        Assert.Equal(request.Id, success.Id);
        Assert.Equal(request.Id, rejection.Id);
        Assert.Same(result, ((ToolCallBlock)success).Result);
        Assert.Null(((ToolCallBlock)success).ErrorCode);
        Assert.Equal(311, ((ToolCallBlock)rejection).ErrorCode);
        Assert.Null(((ToolCallBlock)rejection).Result);
        Assert.Same(task, ((ToolCallBlock)rejection).Task);
    }

    [Fact]
    public void WithResult_DifferentTask_RejectsResult()
    {
        AgentReply request = new ToolCallBlock(Guid.CreateVersion7(), new ExecutionTask("housing.invoice.get"));
        ToolResult result = new ToolResult(Guid.CreateVersion7(), "A01");

        Assert.Throws<ArgumentException>(() => ((ToolCallBlock)request).WithResult(result));
    }
}
