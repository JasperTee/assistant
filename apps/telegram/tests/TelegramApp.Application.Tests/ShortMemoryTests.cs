namespace TelegramApp.Application.Tests;

public class ShortMemoryTests
{
    private readonly FakeClock _clock = new FakeClock();
    private readonly ShortMemory _memory;

    public ShortMemoryTests() => _memory = new ShortMemory(_clock);

    [Fact]
    public void Recall_MoreThanTwentyMessages_OnlyTheLastTwenty()
    {
        foreach (int number in Enumerable.Range(1, 11))
        {
            _memory.Remember("Owner", $"question {number}");
            _memory.Remember("You", $"answer {number}");
        }

        string text = _memory.Recall("now");

        Assert.StartsWith("<earlier>\nOwner: question 2\nYou: answer 2\n", text, StringComparison.Ordinal);
        Assert.EndsWith("You: answer 11\n</earlier>\n<message>\nnow\n</message>", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Recall_ADayLater_Forgotten()
    {
        _memory.Remember("Owner", "old");
        _clock.Now = _clock.Now.AddHours(23);
        _memory.Remember("Owner", "new");
        _clock.Now = _clock.Now.AddHours(2);

        Assert.Equal("<earlier>\nOwner: new\n</earlier>\n<message>\nnow\n</message>", _memory.Recall("now"));
    }

    [Theory]
    [InlineData("call 0900 000 001 today", "call (a number) today")]
    [InlineData("card 001-002-003-004", "card (a number)")]
    [InlineData("P1 1315, P2 1042 on 5/12", "P1 1315, P2 1042 on 5/12")]
    [InlineData("rent 3.000.000", "rent 3.000.000")]
    public void Remember_APhoneOrIdNumber_LeftOut(string message, string remembered)
    {
        _memory.Remember("Owner", message);

        Assert.Contains($"Owner: {remembered}\n", _memory.Recall("now"), StringComparison.Ordinal);
    }
}
