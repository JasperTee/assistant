using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using ErrorInfo = Google.Rpc.ErrorInfo;
using PreconditionFailure = Google.Rpc.PreconditionFailure;

namespace Assistant.Tests;

public class InvoiceErrorsTests
{
    private const string RawMessage = "Transport text must stay private";

    private static async Task<InvoiceResult.Failed> FailAsync(RpcException error)
    {
        RecordingCallInvoker housing = new RecordingCallInvoker { Failure = error };

        InvoiceResult result = await new GrpcInvoiceReader(housing).GetAsync(Guid.CreateVersion7(), RecordingCallInvoker.Number, CancellationToken.None);

        Assert.Single(housing.Calls);
        Assert.DoesNotContain(RawMessage, result.ToString(), StringComparison.Ordinal);
        return Assert.IsType<InvoiceResult.Failed>(result);
    }

    [Theory]
    [InlineData(StatusCode.Unauthenticated, InvoiceFailure.Denied)]
    [InlineData(StatusCode.PermissionDenied, InvoiceFailure.Denied)]
    [InlineData(StatusCode.InvalidArgument, InvoiceFailure.InvalidInput)]
    [InlineData(StatusCode.NotFound, InvoiceFailure.NotFound)]
    [InlineData(StatusCode.FailedPrecondition, InvoiceFailure.Refused)]
    [InlineData(StatusCode.Aborted, InvoiceFailure.Conflict)]
    [InlineData(StatusCode.Unavailable, InvoiceFailure.Unavailable)]
    [InlineData(StatusCode.DeadlineExceeded, InvoiceFailure.Unavailable)]
    [InlineData(StatusCode.Internal, InvoiceFailure.Unexpected)]
    [InlineData(StatusCode.Cancelled, InvoiceFailure.Unexpected)]
    public async Task Get_RpcFailure_ClassifiedWithoutRetry(StatusCode status, InvoiceFailure expected)
    {
        InvoiceResult.Failed failure = await FailAsync(new RpcException(new Status(status, RawMessage)));

        Assert.Equal(expected, failure.Reason);
        Assert.Null(failure.RuleCode);
        Assert.Empty(failure.Violations);
    }

    [Fact]
    public async Task Get_WorkflowRefused_KeepsValidHousingDetailsInOrder()
    {
        Google.Rpc.Status status = new Google.Rpc.Status { Code = (int)StatusCode.FailedPrecondition, Message = RawMessage };
        status.Details.Add(Any.Pack(new ErrorInfo { Domain = "other", Reason = "100" }));
        status.Details.Add(Any.Pack(new ErrorInfo { Domain = "housing", Reason = "bad" }));
        Any corrupt = Any.Pack(new ErrorInfo());
        corrupt.Value = ByteString.CopyFrom(0xff);
        status.Details.Add(corrupt);
        status.Details.Add(Any.Pack(new ErrorInfo { Domain = "housing", Reason = "401" }));
        PreconditionFailure problems = new PreconditionFailure();
        problems.Violations.Add(new PreconditionFailure.Types.Violation { Type = "402", Subject = "A_P2", Description = RawMessage });
        problems.Violations.Add(new PreconditionFailure.Types.Violation { Type = "bad", Subject = "A_P3" });
        problems.Violations.Add(new PreconditionFailure.Types.Violation { Type = "325", Subject = "A_P1 ELEC" });
        status.Details.Add(Any.Pack(problems));

        InvoiceResult.Failed failure = await FailAsync(status.ToRpcException());

        Assert.Equal(InvoiceFailure.Refused, failure.Reason);
        Assert.Equal(401, failure.RuleCode);
        Assert.Equal([new InvoiceViolation(402, "A_P2"), new InvoiceViolation(325, "A_P1 ELEC")], failure.Violations);
    }

    [Fact]
    public async Task Get_MalformedTrailer_PreservesStatus()
    {
        Metadata trailers = new Metadata { { "grpc-status-details-bin", new byte[] { 0xff } } };

        InvoiceResult.Failed failure = await FailAsync(new RpcException(new Status(StatusCode.NotFound, RawMessage), trailers));

        Assert.Equal(InvoiceFailure.NotFound, failure.Reason);
        Assert.Null(failure.RuleCode);
        Assert.Empty(failure.Violations);
    }
}
