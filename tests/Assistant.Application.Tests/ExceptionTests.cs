using System.Reflection;
using Assistant.Application.Ports;
using Assistant.Domain;
using Assistant.Domain.Execution;

namespace Assistant.Application.Tests;

public class ExceptionTests
{
    [Fact]
    public void RunnerException_Rules_KeepTheirNumbersAndExplanations()
    {
        Dictionary<string, int> expected = new Dictionary<string, int>
        {
            { nameof(RunnerException.InvalidReply), 301 },
            { nameof(RunnerException.RoundLimit), 302 },
            { nameof(RunnerException.ConversationDenied), 303 },
            { nameof(RunnerException.ToolDenied), 311 },
            { nameof(RunnerException.ConfirmationRequired), 312 },
            { nameof(RunnerException.InvalidToolResult), 313 },
            { nameof(RunnerException.ScheduleDenied), 314 },
        };

        Dictionary<string, AssistantError> rules = typeof(RunnerException).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(field => field.Name, field => Assert.IsType<AssistantError>(field.GetValue(null)), StringComparer.Ordinal);

        Assert.Equal(expected.Count, rules.Count);
        Assert.Equal(rules.Count, rules.Values.Select(rule => rule.Code).Distinct().Count());
        foreach ((string name, AssistantError rule) in rules)
        {
            Assert.Equal(expected[name], rule.Code);
            Assert.InRange(rule.Code, 300, 399);
            Assert.False(string.IsNullOrWhiteSpace(rule.Explanation));
            AssistantException error = new RunnerException(rule);
            Assert.Same(rule, error.Error);
            Assert.Equal(rule.Explanation, error.Message);
        }
    }

    [Fact]
    public void RunnerException_RuleFromDomain_RejectsError()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RunnerException(ExecutionException.InvalidArguments));
    }

    [Fact]
    public void ToolException_SameCodeAsRunner_KeepsTheServiceAndRuleSeparate()
    {
        ToolException error = new ToolException("housing", 311, "Duplicate charge type.");

        Assert.IsNotAssignableFrom<AssistantException>(error);
        Assert.Equal("housing", error.Service);
        Assert.Equal(RunnerException.ToolDenied.Code, error.Code);
        Assert.Equal("Duplicate charge type.", error.Explanation);
    }

    [Fact]
    public void ToolException_MissingServiceOrExplanation_RejectsError()
    {
        Assert.Throws<ArgumentException>(() => new ToolException(" ", 311, "Duplicate charge type."));
        Assert.Throws<ArgumentException>(() => new ToolException("housing", 311, " "));
    }
}
