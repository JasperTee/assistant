namespace Assistant.Application.Messaging;

internal static class ResponseComposer
{
    internal static OutgoingMessage Compose(ToolDefinition tool, string key, Guid ownerId, Attempt attempt, ToolResult result)
    {
        if (result is null || result.Schema != tool.Contract || result.ServiceOwnerId != ownerId || result.AttemptId != attempt.Id)
        {
            return new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidResponse);
        }

        if (result is ToolResult.Failure { Error: { } error } && Enum.IsDefined(error.Reason))
        {
            return error with { Violations = error.Violations?.ToArray() };
        }

        return tool.Project(key, result) ?? new OutgoingMessage.Failed(OutgoingMessage.Failure.InvalidResponse);
    }
}
