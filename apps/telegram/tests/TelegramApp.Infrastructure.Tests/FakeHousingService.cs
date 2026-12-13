using Grpc.Core;
using Housing.Api.Contracts;

namespace TelegramApp.Infrastructure.Tests;

/// <summary>The housing service in memory: it answers the workbook's question, remembers every other call and refuses the ones it is told to.</summary>
internal sealed class FakeHousingService(Everything all) : CallInvoker
{
    public Everything All { get; } = all;

    /// <summary>The owner's id the question was asked with.</summary>
    public string? AskedFor { get; private set; }

    /// <summary>Done while the question is asked.</summary>
    public Action WhileAsked { get; set; } = () => { };

    /// <summary>The calls other than the question: their name, the request and the owner's id they carried.</summary>
    public List<(string Name, object Request, string? OwnerId)> Calls { get; } = [];

    /// <summary>The calls to refuse, with the reason.</summary>
    public Dictionary<string, string> Refusals { get; } = [];

    /// <summary>The id <c>AddOwner</c> gives.</summary>
    public Guid NewOwnerId { get; } = Guid.CreateVersion7();

    /// <summary>What a call answers, made from its request, for the calls a test sets; the others answer an empty message.</summary>
    public Dictionary<string, Func<object, object>> Answers { get; } = [];

    /// <summary>The ids given by the calls that add a person or a paper, in order.</summary>
    public List<string> Given { get; } = [];

    public T Request<T>(string name) => (T)Assert.Single(Calls, call => call.Name == name).Request;

    public List<T> Requests<T>(string name) => Calls.Where(call => call.Name == name).Select(call => (T)call.Request).ToList();

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
    {
        if (method.Name == "GetEverything")
        {
            AskedFor = options.Headers?.GetValue("owner-id");
            WhileAsked();
            return Answer((TResponse)(object)All.Clone());
        }

        Calls.Add((method.Name, request, options.Headers?.GetValue("owner-id")));
        if (Refusals.TryGetValue(method.Name, out string? reason))
        {
            return new AsyncUnaryCall<TResponse>(
                Task.FromException<TResponse>(new RpcException(new Status(StatusCode.FailedPrecondition, reason))), Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess, () => new Metadata(), () => { });
        }

        object answer = Activator.CreateInstance<TResponse>()!;
        if (Answers.TryGetValue(method.Name, out Func<object, object>? make))
        {
            answer = make(request!);
        }
        else if (method.Name == "AddOwner")
        {
            answer = new Person { Id = NewOwnerId.ToString() };
        }
        else if (answer is Person or Document)
        {
            string id = Guid.CreateVersion7().ToString();
            Given.Add(id);
            answer = answer is Person ? new Person { Id = id } : new Document { Id = id };
        }
        else if (answer is TakenIn)
        {
            string id = Guid.CreateVersion7().ToString();
            Given.Add(id);
            answer = new TakenIn { Lease = new Document { Id = id } };
        }

        return Answer((TResponse)answer);
    }

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
        throw new NotSupportedException();

    public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
        throw new NotSupportedException();

    public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) =>
        throw new NotSupportedException();

    public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) =>
        throw new NotSupportedException();

    private static AsyncUnaryCall<TResponse> Answer<TResponse>(TResponse response) =>
        new AsyncUnaryCall<TResponse>(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
}

/// <summary>The owner's id and move-in rule kept in memory.</summary>
internal sealed class FakeOwner : IHousingOwner
{
    public Guid? Id { get; set; }

    public bool MoveInsOn { get; set; }

    public Task<bool> MoveInsOnAsync(CancellationToken cancellationToken) => Task.FromResult(MoveInsOn);

    public Task TurnMoveInsAsync(bool turnedOn, CancellationToken cancellationToken)
    {
        MoveInsOn = Id is not null && turnedOn;
        return Task.CompletedTask;
    }

    public Task<Guid?> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Id);

    public Task SaveAsync(Guid id, CancellationToken cancellationToken)
    {
        Id = id;
        return Task.CompletedTask;
    }
}

/// <summary>A clock at 2026-12-10 20:00 UTC: already 2026-12-11 in the owner's zone, seven hours ahead.</summary>
internal sealed class FakeTime : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 10, 20, 0, 0, TimeSpan.Zero);
}
