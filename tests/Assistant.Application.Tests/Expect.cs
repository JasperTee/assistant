using Assistant.Domain;

namespace Assistant.Application.Tests;

internal static class Expect
{
    public static async Task<TException> RuleAsync<TException>(AssistantError rule, Func<Task> action)
        where TException : AssistantException
    {
        TException thrown = await Assert.ThrowsAsync<TException>(action);
        Assert.Same(rule, thrown.Error);
        Assert.Equal(rule.Explanation, thrown.Message);
        Assert.DoesNotContain("Private details.", thrown.Message, StringComparison.Ordinal);
        return thrown;
    }
}
