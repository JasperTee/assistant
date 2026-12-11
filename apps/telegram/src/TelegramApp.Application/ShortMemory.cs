using System.Text;
using System.Text.RegularExpressions;

namespace TelegramApp.Application;

/// <summary>
/// The last messages of the conversation, so the owner can say "and the other one?" (ADR-58). Only in memory: never written anywhere, and
/// gone when the app restarts.
/// </summary>
/// <param name="time">The clock.</param>
public sealed partial class ShortMemory(TimeProvider time)
{
    private const int MostMessages = 20;
    private static readonly TimeSpan Kept = TimeSpan.FromHours(24);

    private readonly Queue<(DateTimeOffset At, string Line)> _lines = new Queue<(DateTimeOffset At, string Line)>();

    /// <summary>Remember one message, without any phone or ID number in it.</summary>
    /// <param name="who">"Owner", "You" for the LLM, or "App" for a command the code ran.</param>
    /// <param name="what">The words, or the command's name: never what the command found.</param>
    public void Remember(string who, string what)
    {
        _lines.Enqueue((time.GetUtcNow(), $"{who}: {LongNumber().Replace(what, "(a number)")}"));
        if (_lines.Count > MostMessages)
        {
            _lines.Dequeue();
        }
    }

    /// <summary>Put what is remembered before a new message.</summary>
    /// <param name="message">What the owner sent now.</param>
    /// <returns>The text for the LLM.</returns>
    public string Recall(string message)
    {
        DateTimeOffset oldest = time.GetUtcNow() - Kept;
        while (_lines.TryPeek(out (DateTimeOffset At, string Line) first) && first.At < oldest)
        {
            _lines.Dequeue();
        }

        StringBuilder text = new StringBuilder();
        if (_lines.Count > 0)
        {
            text.Append("<earlier>\n").AppendJoin('\n', _lines.Select(line => line.Line)).Append("\n</earlier>\n");
        }

        return text.Append("<message>\n").Append(message).Append("\n</message>").ToString();
    }

    // nine digits or more, also written in groups: a phone, an ID card, a bank account
    [GeneratedRegex(@"\d(?:[ .-]?\d){8,}")]
    private static partial Regex LongNumber();
}
