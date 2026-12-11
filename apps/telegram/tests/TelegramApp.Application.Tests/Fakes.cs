namespace TelegramApp.Application.Tests;

/// <summary>A Telegram in memory that keeps updates the way the real one does: until a call says it has them.</summary>
internal sealed class FakeTelegram : ITelegram
{
    private readonly List<IncomingMessage> _waiting = [];

    /// <summary>What was sent, and to whom.</summary>
    public List<(long UserId, string Text)> Sent { get; } = [];

    /// <summary>True to fail the next reply.</summary>
    public bool FailsToSend { get; set; }

    public void Deliver(params IncomingMessage[] messages) => _waiting.AddRange(messages);

    public Task<IReadOnlyList<IncomingMessage>> ReceiveAsync(long? after, CancellationToken cancellationToken)
    {
        if (after is { } last)
        {
            // forget that one and the ones before it, then answer with the higher numbers only
            _waiting.RemoveAll(message => message.UpdateId <= last);
        }

        return Task.FromResult<IReadOnlyList<IncomingMessage>>(_waiting.ToList());
    }

    public Task SendAsync(long userId, string text, CancellationToken cancellationToken)
    {
        if (FailsToSend)
        {
            FailsToSend = false;
            throw new HttpRequestException("no network");
        }

        Sent.Add((userId, text));
        return Task.CompletedTask;
    }
}

internal sealed class FakeHandledUpdates : IHandledUpdates
{
    private readonly HashSet<(string, long)> _taken = [];

    public Task<bool> TryTakeAsync(string bot, long updateId, CancellationToken cancellationToken) => Task.FromResult(_taken.Add((bot, updateId)));
}

internal sealed class FakeHousing : IHousing
{
    /// <summary>What the service answers; null to fail.</summary>
    public bool? Up { get; set; } = true;

    public Task<bool> IsUpAsync(CancellationToken cancellationToken) => Task.FromResult(Up ?? throw new InvalidOperationException("broken"));
}

/// <summary>An LLM that answers what it is told to, in order, and remembers what it was asked.</summary>
internal sealed class FakeLlm : ILlmProvider
{
    private readonly Queue<LlmReply> _replies = new Queue<LlmReply>();

    public List<LlmRequest> Asked { get; } = [];

    public void Answers(string? text = null, string? command = null, decimal cost = 0.01m, string? language = null) =>
        _replies.Enqueue(new LlmReply(text, command, language, cost));

    public Task<LlmReply> AskAsync(LlmRequest request, CancellationToken cancellationToken)
    {
        Asked.Add(request);
        return Task.FromResult(_replies.TryDequeue(out LlmReply? reply) ? reply : throw new HttpRequestException("no LLM"));
    }
}

internal sealed class FakeSpending : ILlmSpending
{
    public Dictionary<DateOnly, decimal> Months { get; } = [];

    public Task<decimal> GetAsync(DateOnly month, CancellationToken cancellationToken) => Task.FromResult(Months.GetValueOrDefault(month));

    public Task<decimal> AddAsync(DateOnly month, decimal cost, CancellationToken cancellationToken)
    {
        Months[month] = Months.GetValueOrDefault(month) + cost;
        return GetAsync(month, cancellationToken);
    }
}

internal sealed class FakeTranslations : ITranslations
{
    /// <summary>What is kept, by language and English words: "fr:Everything is running."</summary>
    public Dictionary<string, string> Saved { get; } = [];

    public Task<IReadOnlyDictionary<string, string>> GetAsync(string language, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyDictionary<string, string>>(
            Saved.Where(pair => pair.Key.StartsWith(language + ":", StringComparison.Ordinal)).ToDictionary(pair => pair.Key[(language.Length + 1)..], pair => pair.Value));
    }

    public Task SaveAsync(string language, IReadOnlyDictionary<string, string> translations, CancellationToken cancellationToken)
    {
        foreach ((string english, string text) in translations)
        {
            Saved.Add($"{language}:{english}", text);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A clock that stands still until it is moved; its local time is UTC.</summary>
internal sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => Now;
}
