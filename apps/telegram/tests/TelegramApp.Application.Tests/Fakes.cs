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
