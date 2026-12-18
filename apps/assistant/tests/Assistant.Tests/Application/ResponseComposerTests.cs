using Assistant.Application.Tools;
using Assistant.Contracts;
using static Assistant.Tests.Application.ReadScenario;

namespace Assistant.Tests.Application;

public class ResponseComposerTests
{
    [Theory]
    [InlineData("number")]
    [InlineData("owner")]
    [InlineData("attempt")]
    [InlineData("schema")]
    [InlineData("type")]
    [InlineData("month")]
    public async Task Compose_MismatchedOrMalformedResponses_AreNotDisclosed(string mismatch)
    {
        ReadScenario s = new ReadScenario();
        s.Respond = attempt => mismatch == "type"
            ? new ToolResult.Data<string>(Schema, s.Access.ServiceOwnerId, attempt.Id, "untrusted")
            : new ToolResult.Data<InvoiceView>(
                mismatch == "schema" ? Schema with { Service = "other" } : Schema,
                mismatch == "owner" ? Guid.CreateVersion7() : s.Access.ServiceOwnerId,
                mismatch == "attempt" ? Guid.CreateVersion7() : attempt.Id,
                Invoice with { Number = mismatch == "number" ? "INV-999" : Invoice.Number, Month = mismatch == "month" ? 13 : 1 });
        Assert.Equal(new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidResponse), await s.RunAsync(s.Command()));
        Assert.Equal(1, s.Invocations);
    }

    [Fact]
    public async Task Compose_Refused_PreservesOrderedSafeViolations()
    {
        ReadScenario s = new ReadScenario();
        OutgoingMessage.Violation[] violations = [new OutgoingMessage.Violation(20, "area"), new OutgoingMessage.Violation(3, "room")];
        s.Respond = attempt => new ToolResult.Failure(Schema, s.Access.ServiceOwnerId, attempt.Id,
            new OutgoingMessage.Failed(OutgoingMessage.Failure.Refused, 45, violations));
        OutgoingMessage.Failed failure = Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Command()));
        Assert.Equal(45, failure.RuleCode);
        Assert.Equal(violations, failure.Violations);
        Assert.NotSame(violations, failure.Violations);
    }
}
