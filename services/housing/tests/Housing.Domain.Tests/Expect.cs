namespace Housing.Domain.Tests;

// asserts that a business rule was refused with the right exception and rule
internal static class Expect
{
    public static TException Rule<TException>(HousingError error, Action action)
        where TException : HousingException => Check(error, Assert.Throws<TException>(action));

    // for calls that return a value, such as a constructor
    public static TException Rule<TException>(HousingError error, Func<object?> action)
        where TException : HousingException => Check(error, Assert.Throws<TException>(action));

    private static TException Check<TException>(HousingError error, TException thrown)
        where TException : HousingException
    {
        Assert.Equal(error, thrown.Error);
        return thrown;
    }
}
