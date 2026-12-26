using System.Reflection;
using Assistant.Domain.Assistants;
using Assistant.Domain.Execution;

namespace Assistant.Domain.Tests;

public class ExceptionTests
{
    [Fact]
    public void AgentException_Rules_KeepTheirNumbersAndExplanations()
    {
        AssertRules(typeof(AgentException), 100, new Dictionary<string, int>
        {
            { nameof(AgentException.InvalidAssistant), 101 },
            { nameof(AgentException.InvalidTool), 102 },
            { nameof(AgentException.InvalidMessage), 111 },
            { nameof(AgentException.InvalidMemory), 121 },
            { nameof(AgentException.DuplicateMemory), 122 },
            { nameof(AgentException.MemoriesChanged), 123 },
        });
    }

    [Fact]
    public void ExecutionException_Rules_KeepTheirNumbersAndExplanations()
    {
        AssertRules(typeof(ExecutionException), 200, new Dictionary<string, int>
        {
            { nameof(ExecutionException.InvalidOperationName), 201 },
            { nameof(ExecutionException.InvalidArguments), 202 },
            { nameof(ExecutionException.InvalidSchedule), 211 },
            { nameof(ExecutionException.ScheduleNotDue), 212 },
            { nameof(ExecutionException.ScheduleFinished), 213 },
            { nameof(ExecutionException.InvalidInterval), 214 },
            { nameof(ExecutionException.InvalidScheduleRange), 215 },
        });
    }

    [Fact]
    public void Create_WrongGroupOrMissingRule_RejectsError()
    {
        Assert.True(typeof(AssistantException).IsAbstract);
        Assert.Throws<ArgumentOutOfRangeException>(() => new AgentException(ExecutionException.InvalidArguments));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExecutionException(AgentException.InvalidTool));
        Assert.Throws<ArgumentNullException>(() => new AgentException(null!));
    }

    [Fact]
    public void Create_SpecificMessage_KeepsTheOriginalRule()
    {
        AssistantException error = new ExecutionException(ExecutionException.InvalidInterval, "The interval was zero.");

        Assert.Same(ExecutionException.InvalidInterval, error.Error);
        Assert.Equal("The interval was zero.", error.Message);
        Assert.NotEqual(error.Error.Explanation, error.Message);
    }

    private static void AssertRules(Type kind, int firstCode, Dictionary<string, int> expected)
    {
        Dictionary<string, AssistantError> rules = kind.GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(field => field.Name, field => Assert.IsType<AssistantError>(field.GetValue(null)), StringComparer.Ordinal);

        Assert.Equal(expected.Count, rules.Count);
        Assert.Equal(rules.Count, rules.Values.Select(rule => rule.Code).Distinct().Count());
        foreach ((string name, AssistantError rule) in rules)
        {
            Assert.Equal(expected[name], rule.Code);
            Assert.InRange(rule.Code, firstCode, firstCode + 99);
            Assert.False(string.IsNullOrWhiteSpace(rule.Explanation));
        }
    }
}
