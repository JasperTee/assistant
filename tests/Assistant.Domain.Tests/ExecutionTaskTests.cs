using System.Text.Json;
using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

public class ExecutionTaskTests
{
    [Fact]
    public void Create_RepeatedOperation_AssignsDistinctInvocationIds()
    {
        const string Operation = "housing.invoice.get";

        ExecutionTask first = new ExecutionTask(Operation);
        ExecutionTask second = new ExecutionTask(Operation);

        Assert.Equal(7, first.Id.Version);
        Assert.Equal(7, second.Id.Version);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(Operation, first.Operation);
        Assert.Equal("{}", first.Arguments.GetRawText());
    }

    [Fact]
    public void Create_JsonDocumentDisposed_KeepsTheApprovedArguments()
    {
        ExecutionTask task;
        using (JsonDocument document = JsonDocument.Parse("""{"number":"A01","options":[1,true]}"""))
        {
            task = new ExecutionTask("housing.invoice.get", document.RootElement);
        }

        Assert.Equal("A01", task.Arguments.GetProperty("number").GetString());
        Assert.True(task.Arguments.GetProperty("options")[1].GetBoolean());
        Assert.DoesNotContain("A01", task.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Create_BlankOperation_RejectsTask()
    {
        Expect.Rule<ExecutionException>(ExecutionException.InvalidOperationName, () => _ = new ExecutionTask(" "));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    public void Create_NonObjectArguments_RejectsTask(string json)
    {
        Expect.Rule<ExecutionException>(ExecutionException.InvalidArguments,
            () => _ = new ExecutionTask("housing.invoice.get", JsonElement.Parse(json)));
    }
}
