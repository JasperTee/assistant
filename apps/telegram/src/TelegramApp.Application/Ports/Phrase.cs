namespace TelegramApp.Application.Ports;

/// <summary>Something to say: fixed words with the values the code puts in them.</summary>
/// <param name="English">One of <see cref="FixedWords"/>, with {0}, {1} and so on.</param>
/// <param name="Values">A text, a whole number, an amount or a day for each of them, in order.</param>
public sealed record Phrase(string English, params IReadOnlyList<object> Values);
