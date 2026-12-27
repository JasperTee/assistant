using System.Reflection;

namespace Assistant.Infrastructure.Tests;

public class ExceptionTests
{
    [Fact]
    public void InfrastructureException_Rules_PreserveCodesAndSafeMessages()
    {
        Dictionary<string, int> expected = new Dictionary<string, int>
        {
            ["DatabaseUnavailable"] = 401,
            ["McpUnavailable"] = 411,
            ["LlmUnavailable"] = 421,
            ["InvalidLlmConfiguration"] = 422,
        };
        FieldInfo[] fields = typeof(InfrastructureException).GetFields(BindingFlags.Public | BindingFlags.Static);

        Assert.Equal(expected.Count, fields.Length);
        foreach (FieldInfo field in fields)
        {
            AssistantError rule = Assert.IsType<AssistantError>(field.GetValue(null));
            AssistantException error = new InfrastructureException(rule);
            Assert.Same(rule, error.Error);
            Assert.Equal(expected[field.Name], rule.Code);
            Assert.False(string.IsNullOrWhiteSpace(error.Message));
            Assert.Equal(rule.Explanation, error.Message);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureException(RunnerException.ToolDenied));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InfrastructureException(new AssistantError(500, "Invalid.")));
        Assert.Throws<ArgumentNullException>(() => new InfrastructureException(null!));
    }
}
