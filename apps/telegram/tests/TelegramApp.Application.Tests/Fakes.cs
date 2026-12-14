namespace TelegramApp.Application.Tests;

/// <summary>A Telegram in memory that keeps updates the way the real one does: until a call says it has them.</summary>
internal sealed class FakeTelegram : ITelegram
{
    private readonly List<IncomingMessage> _waiting = [];

    /// <summary>What was sent, and to whom.</summary>
    public List<(long UserId, string Text)> Sent { get; } = [];

    /// <summary>The button under each message sent, by its place in <see cref="Sent"/>: its words and what it brings back.</summary>
    public Dictionary<int, (string Label, string Data)> Buttons { get; } = [];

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

    public async Task SendAsync(long userId, string text, string label, string data, CancellationToken cancellationToken)
    {
        await SendAsync(userId, text, cancellationToken);
        Buttons[Sent.Count - 1] = (label, data);
    }

    /// <summary>The pictures sent: to whom, the file and the words under it.</summary>
    public List<(long UserId, string Path, string Caption)> Photos { get; } = [];

    public Task SendPhotoAsync(long userId, string path, string caption, CancellationToken cancellationToken)
    {
        Photos.Add((userId, path, caption));
        return Task.CompletedTask;
    }
}

/// <summary>Invoice images that are not drawn: what each would show is remembered.</summary>
internal sealed class FakeInvoiceImages : IInvoiceImages
{
    public List<(string Number, IReadOnlyList<string> Lines)> Saved { get; } = [];

    /// <summary>True to fail every image.</summary>
    public bool Fails { get; set; }

    public Task<SavedImage> SaveAsync(string number, IReadOnlyList<string> lines, CancellationToken cancellationToken)
    {
        if (Fails)
        {
            throw new IOException("disk full");
        }

        Saved.Add((number, lines));
        return Task.FromResult(new SavedImage($"{number}.png", number[..7], $"/invoices/{number[..7]}/{number}.png"));
    }
}

/// <summary>A workbook that answers what it is told to, and remembers what it saved.</summary>
internal sealed class FakeWorkbook : IWorkbook
{
    public WorkbookCheck Check { get; set; } = new WorkbookCheck(WorkbookAnswer.Written, [], [], []);

    public WorkbookSaved? Saving { get; set; }

    public List<WorkbookCheck> Saved { get; } = [];

    public Task<WorkbookCheck> CheckAsync(CancellationToken cancellationToken) => Task.FromResult(Check);

    public async Task<WorkbookSaved> SaveAsync(WorkbookCheck check, CancellationToken cancellationToken)
    {
        Saved.Add(check);
        if (Saving is { } answer)
        {
            return answer;
        }

        foreach (WorkbookChange change in check.Changes)
        {
            await change.SaveAsync(cancellationToken);
        }

        return new WorkbookSaved(WorkbookAnswer.Written, check.Changes.Count);
    }
}

/// <summary>The owner kept in memory: saved, with the move-in rule off, until a test says otherwise.</summary>
internal sealed class FakeOwners : IHousingOwner
{
    public Guid? Id { get; set; } = Guid.Parse("018f0000-0000-7000-8000-000000000001");

    public bool MoveInsOn { get; set; }

    public List<bool> Turned { get; } = [];

    public Task<Guid?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Id);

    public Task SaveAsync(Guid id, CancellationToken cancellationToken)
    {
        Id = id;
        return Task.CompletedTask;
    }

    public Task<bool> MoveInsOnAsync(CancellationToken cancellationToken) => Task.FromResult(MoveInsOn);

    public Task TurnMoveInsAsync(bool turnedOn, CancellationToken cancellationToken)
    {
        Turned.Add(turnedOn);
        MoveInsOn = turnedOn;
        return Task.CompletedTask;
    }
}

/// <summary>Bills that answer what they are told to, and remember what they were given.</summary>
internal sealed class FakeBilling : IBilling
{
    public string Rooms { get; set; } = string.Empty;

    public DraftList Answer { get; set; } = new DraftList([], [], [], []);

    public IssuedList Issuing { get; set; } = new IssuedList([], null, []);

    public List<IssuedInvoice> Invoices { get; } = [];

    public List<(string Number, SavedImage Image)> Images { get; } = [];

    public List<(IReadOnlyList<GivenReading> Readings, DateOnly ReadOn)> Recorded { get; } = [];

    public List<(GivenCharge Charge, DateOnly AddedOn)> Added { get; } = [];

    public List<(IReadOnlyList<ShownDraft> Drafts, DateOnly IssuedOn)> Issued { get; } = [];

    public Task<string> RoomsAsync(CancellationToken cancellationToken) => Task.FromResult(Rooms);

    public Task<DraftList> RecordAsync(IReadOnlyList<GivenReading> readings, DateOnly readOn, CancellationToken cancellationToken)
    {
        Recorded.Add((readings, readOn));
        return Task.FromResult(Answer);
    }

    public Task<DraftList> AddChargeAsync(GivenCharge charge, DateOnly addedOn, CancellationToken cancellationToken)
    {
        Added.Add((charge, addedOn));
        return Task.FromResult(Answer);
    }

    public Task<DraftList> DraftsAsync(CancellationToken cancellationToken) => Task.FromResult(Answer);

    public List<Phrase> Reminders { get; } = [];

    public List<DateOnly> AskedOn { get; } = [];

    public Task<IReadOnlyList<Phrase>> CollectionDayAsync(DateOnly today, CancellationToken cancellationToken)
    {
        AskedOn.Add(today);
        return Task.FromResult<IReadOnlyList<Phrase>>(Reminders);
    }

    public PaymentPlan Plan { get; set; } = new PaymentPlan([], [], "AT1_P3", new DateOnly(2026, 12, 10), [], null);

    public List<(GivenPayment Payment, DateOnly PaidOn)> Planned { get; } = [];

    public List<PaymentPlan> Paid { get; } = [];

    public List<Phrase> Unpaid { get; } = [];

    public List<bool> AskedUnpaid { get; } = [];

    public Task<PaymentPlan> PlanPaymentAsync(GivenPayment payment, DateOnly paidOn, CancellationToken cancellationToken)
    {
        Planned.Add((payment, paidOn));
        return Task.FromResult(Plan);
    }

    public Task<IReadOnlyList<Phrase>> PayAsync(PaymentPlan plan, CancellationToken cancellationToken)
    {
        Paid.Add(plan);
        return Task.FromResult<IReadOnlyList<Phrase>>([new Phrase(FixedWords.PaymentRecorded), .. plan.Lines.Skip(1)]);
    }

    public Task<IReadOnlyList<Phrase>> UnpaidAsync(bool lateOnly, DateOnly today, CancellationToken cancellationToken)
    {
        AskedUnpaid.Add(lateOnly);
        return Task.FromResult<IReadOnlyList<Phrase>>(Unpaid);
    }

    public Task<IssuedInvoice?> InvoiceAsync(string numberOrRoom, CancellationToken cancellationToken) =>
        Task.FromResult(Invoices.FirstOrDefault(invoice => invoice.Number == numberOrRoom));

    public Task RecordImageAsync(string number, SavedImage image, CancellationToken cancellationToken)
    {
        Images.Add((number, image));
        return Task.CompletedTask;
    }

    public Task<IssuedList> IssueAsync(IReadOnlyList<ShownDraft> drafts, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        Issued.Add((drafts, issuedOn));
        return Task.FromResult(Issuing);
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

    public void Answers(string? text = null, string? command = null, decimal cost = 0.01m, string? language = null, string? input = null) =>
        _replies.Enqueue(new LlmReply(text, command, language, cost, input is null ? null : System.Text.Json.JsonDocument.Parse(input).RootElement.Clone()));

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
