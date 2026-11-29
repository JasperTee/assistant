namespace Housing.Domain.Tests;

// asserts that a business rule was refused with the right exception and error code
internal static class Expect
{
    public static TException Rule<TException>(HousingErrorCode code, Action action)
        where TException : HousingException
    {
        var error = Assert.Throws<TException>(action);
        Assert.Equal(code, error.Code);
        return error;
    }

    // for calls that return a value, such as a constructor
    public static TException Rule<TException>(HousingErrorCode code, Func<object?> action)
        where TException : HousingException
    {
        var error = Assert.Throws<TException>(action);
        Assert.Equal(code, error.Code);
        return error;
    }
}
