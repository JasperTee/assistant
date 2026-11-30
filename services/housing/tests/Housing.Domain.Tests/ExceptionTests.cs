using System.Reflection;

namespace Housing.Domain.Tests;

public class ExceptionTests
{
    public static TheoryData<Type, int> Kinds => new()
    {
        { typeof(RoomException), 100 },
        { typeof(PersonException), 200 },
        { typeof(InvoiceException), 300 },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void EveryRule_HasAnExplanationAUniqueCodeAndStaysInItsRange(Type kind, int firstCode)
    {
        List<HousingError> rules = kind.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (HousingError)field.GetValue(null)!)
            .ToList();

        Assert.NotEmpty(rules);
        Assert.All(rules, rule => Assert.InRange(rule.Code, firstCode, firstCode + 99));
        Assert.All(rules, rule => Assert.False(string.IsNullOrWhiteSpace(rule.Explanation)));
        Assert.Equal(rules.Count, rules.Select(rule => rule.Code).Distinct().Count());
    }

    [Fact]
    public void RoomException_RuleOfAnotherKind_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RoomException(InvoiceException.MissingReading, "Wrong kind"));
    }

    [Fact]
    public void InvoiceException_KeepsRuleAndMeters()
    {
        Guid meterId = Guid.CreateVersion7();

        HousingException error = new InvoiceException(InvoiceException.MissingReading, "Room 1: 1 meter(s) need a new reading.", [meterId]);

        Assert.Equal(325, error.Error.Code);
        Assert.Contains("needs a reading", error.Error.Explanation, StringComparison.Ordinal);
        Assert.Equal(meterId, Assert.Single(((InvoiceException)error).MeterIds));
    }

    [Fact]
    public void Message_NotGiven_IsTheRulesExplanation()
    {
        HousingException error = new RoomException(RoomException.RoomAlreadyLet);

        Assert.Equal(RoomException.RoomAlreadyLet.Explanation, error.Message);
    }

    [Fact]
    public void Message_Given_AddsTheFacts()
    {
        HousingException error = new InvoiceException(InvoiceException.ReadingLowerThanLast, "1010 is lower than the last reading 1042.");

        Assert.Equal("1010 is lower than the last reading 1042.", error.Message);
    }
}
