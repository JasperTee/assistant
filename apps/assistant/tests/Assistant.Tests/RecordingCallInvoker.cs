using Grpc.Core;
using Housing.Api.Contracts;

namespace Assistant.Tests;

/// <summary>Only the single-invoice method is available to these tests.</summary>
internal sealed class RecordingCallInvoker : CallInvoker
{
    public const string Number = "2026-12-001";

    public Invoice Reply { get; } = new Invoice
    {
        Number = Number,
        Year = 2026,
        Month = 12,
        Status = Housing.Api.Contracts.InvoiceStatus.Issued,
        Total = "-125.25",
        Paid = "-25",
        Balance = "-100.25",
    };

    public RpcException? Failure { get; set; }
    public Action? OnDispatch { get; set; }
    public List<(GetInvoiceRequest Request, CallOptions Options)> Calls { get; } = [];

    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
    {
        Assert.Equal("/housing.v1.Queries/GetInvoice", method.FullName);
        Calls.Add((Assert.IsType<GetInvoiceRequest>(request), options));
        OnDispatch?.Invoke();
        Task<TResponse> result = Failure is null
            ? Task.FromResult((TResponse)(object)Reply)
            : Task.FromException<TResponse>(Failure);
        return new AsyncUnaryCall<TResponse>(result, Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });
    }

    public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
        throw new NotSupportedException();

    public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
        throw new NotSupportedException();

    public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) =>
        throw new NotSupportedException();

    public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(Method<TRequest, TResponse> method, string? host, CallOptions options) =>
        throw new NotSupportedException();
}
