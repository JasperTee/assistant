namespace Housing.Infrastructure.Tests;

/// <summary>Checks that a use case broke a rule: both the exception type and the rule.</summary>
internal static class Expect
{
    public static async Task<TException> RuleAsync<TException>(HousingError error, Func<Task> action)
        where TException : HousingException
    {
        TException thrown = await Assert.ThrowsAsync<TException>(action);
        Assert.Equal(error, thrown.Error);
        return thrown;
    }
}
