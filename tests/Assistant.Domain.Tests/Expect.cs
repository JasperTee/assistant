namespace Assistant.Domain.Tests;

internal static class Expect
{
    public static TException Rule<TException>(AssistantError error, Action action)
        where TException : AssistantException
    {
        TException thrown = Assert.Throws<TException>(action);
        Assert.Equal(error, thrown.Error);
        Assert.Equal(error.Explanation, thrown.Message);
        return thrown;
    }
}
