using Assistant.Application.Tools;
using Assistant.Contracts;
using Housing.Contracts.V1;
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
            : new ToolResult.Data<Invoice>(
                mismatch == "schema" ? Schema with { Service = "other" } : Schema,
                mismatch == "owner" ? Guid.CreateVersion7() : s.Access.ServiceOwnerId,
                mismatch == "attempt" ? Guid.CreateVersion7() : attempt.Id,
                SampleInvoice with { Number = mismatch == "number" ? "INV-999" : SampleInvoice.Number, Month = mismatch == "month" ? 13 : 1 });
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

    [Theory]
    [InlineData(false, OutgoingMessage.Failure.Unavailable)]
    [InlineData(true, OutgoingMessage.Failure.Unavailable)]
    [InlineData(false, OutgoingMessage.Failure.Refused)]
    [InlineData(true, OutgoingMessage.Failure.Refused)]
    public async Task Compose_UnapprovedDetails_ReturnsOnlyClassification(bool text, OutgoingMessage.Failure reason)
    {
        ReadScenario s = new ReadScenario();
        s.Respond = attempt => new ToolResult.Failure(Schema, s.Access.ServiceOwnerId, attempt.Id,
            new OutgoingMessage.Failed(reason, 45, [new OutgoingMessage.Violation(20, "/synthetic/private/note.txt")]));

        OutgoingMessage result = await s.RunAsync(text ? s.Text() : s.Command());
        Assert.Equal(new OutgoingMessage.Failed(reason), result);
        Assert.Equal(1, s.Invocations);
        Assert.Equal(text ? 1 : 0, s.Prompts.Count);
    }

    [Fact]
    public async Task Compose_ViolationsRemainUnchangedAfterDelivery()
    {
        ReadScenario s = new ReadScenario();
        OutgoingMessage.Violation original = new OutgoingMessage.Violation(20, "area");
        OutgoingMessage.Violation[] items = [original];
        OutgoingMessage.Failed error = new OutgoingMessage.Failed(OutgoingMessage.Failure.Refused, 45, items);
        s.Respond = attempt => new ToolResult.Failure(Schema, s.Access.ServiceOwnerId, attempt.Id, error);
        OutgoingMessage.Failed result = Assert.IsType<OutgoingMessage.Failed>(await s.RunAsync(s.Command()));
        items[0] = new OutgoingMessage.Violation(3, "room");
        if (result.Violations is IList<OutgoingMessage.Violation> list)
        {
            Assert.Throws<NotSupportedException>(() => list[0] = items[0]);
        }

        Assert.Equal(original, Assert.Single(result.Violations!));
        Assert.Equal(original, Assert.Single(error.Violations!));
    }
}
