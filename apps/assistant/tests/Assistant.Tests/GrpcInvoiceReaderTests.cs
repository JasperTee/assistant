using System.Globalization;
using Grpc.Core;
using Housing.Contracts.V1;
using Wire = Housing.Api.Contracts;

namespace Assistant.Tests;

public class GrpcInvoiceReaderTests
{
    private readonly RecordingCallInvoker _housing = new RecordingCallInvoker();
    private readonly Guid _owner = Guid.CreateVersion7();

    private Task<InvoiceResult> ReadAsync(CancellationToken cancellationToken = default) =>
        new ReadInvoice(new GrpcInvoiceReader(_housing)).ReadAsync(
            new InvoiceAccess(_owner, true), $" {RecordingCallInvoker.Number} ", cancellationToken);

    [Fact]
    public async Task Read_AllowedOwner_OneScopedCallWithExactFigures()
    {
        using CancellationTokenSource source = new CancellationTokenSource();
        _housing.Reply.IssuedOn = "2026-12-01";
        _housing.Reply.DueOn = "2026-12-10";
        _housing.Reply.Balance = "-100.25000000000000000000000001";
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            InvoiceResult.Found result = Assert.IsType<InvoiceResult.Found>(await ReadAsync(source.Token));

            (Wire.GetInvoiceRequest request, CallOptions options) = Assert.Single(_housing.Calls);
            Assert.Equal(RecordingCallInvoker.Number, request.Number);
            Assert.Equal(source.Token, options.CancellationToken);
            Metadata.Entry header = Assert.Single(options.Headers!);
            Assert.Equal("owner-id", header.Key);
            Assert.Equal(_owner.ToString("D"), header.Value);
            Assert.Equal(new Invoice(RecordingCallInvoker.Number, 2026, 12, InvoiceStatus.Issued,
                -125.25m, -25m, -100.25000000000000000000000001m, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 10)), result.Invoice);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task Read_VoidedWithoutDates_PreservesAbsentDatesAndExactLimits()
    {
        _housing.Reply.Status = Wire.InvoiceStatus.Voided;
        _housing.Reply.Total = "79228162514264337593543950335.00";
        _housing.Reply.Paid = "+0.00000000000000000000000000010";

        InvoiceResult.Found result = Assert.IsType<InvoiceResult.Found>(await ReadAsync());

        Assert.Equal(new Invoice(RecordingCallInvoker.Number, 2026, 12, InvoiceStatus.Voided,
            decimal.MaxValue, 0.0000000000000000000000000001m, -100.25m, null, null), result.Invoice);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1,234")]
    [InlineData("1,2")]
    [InlineData(" 12")]
    [InlineData("12\0")]
    [InlineData("1e2")]
    [InlineData("79228162514264337593543950336")]
    [InlineData("79228162514264337593543950334.1")]
    [InlineData("0.00000000000000000000000000001")]
    [InlineData("1.23456789012345678901234567891")]
    public async Task Read_InexactOrInvalidAmount_RejectsEntireReply(string amount)
    {
        _housing.Reply.Total = amount;

        await AssertInvalidAsync(_housing);
    }

    [Fact]
    public async Task Read_InvalidField_NeverReturnsAPartialInvoice()
    {
        Action<Wire.Invoice>[] corrupt =
        [
            invoice => invoice.ClearNumber(),
            invoice => invoice.Number = "2026-12-002",
            invoice => invoice.Status = Wire.InvoiceStatus.Draft,
            invoice => invoice.Status = (Wire.InvoiceStatus)99,
            invoice => invoice.Year = 0,
            invoice => invoice.Year = 10000,
            invoice => invoice.Month = 0,
            invoice => invoice.Month = 13,
            invoice => invoice.IssuedOn = "",
            invoice => invoice.IssuedOn = "2026-02-29",
            invoice => invoice.DueOn = "2026-2-01",
            invoice => invoice.Paid = "invalid",
            invoice => invoice.Balance = "invalid",
        ];

        foreach (Action<Wire.Invoice> change in corrupt)
        {
            RecordingCallInvoker housing = new RecordingCallInvoker();
            change(housing.Reply);
            await AssertInvalidAsync(housing);
        }
    }

    private async Task AssertInvalidAsync(RecordingCallInvoker housing)
    {
        InvoiceResult result = await new GrpcInvoiceReader(housing).GetAsync(_owner, RecordingCallInvoker.Number, CancellationToken.None);
        Assert.Equal(InvoiceFailure.InvalidResponse, Assert.IsType<InvoiceResult.Failed>(result).Reason);
        Assert.Single(housing.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Read_CancelledDuringDispatch_PropagatesCancellation(bool rpcFailed)
    {
        using CancellationTokenSource source = new CancellationTokenSource();
        _housing.OnDispatch = source.Cancel;
        if (rpcFailed)
        {
            _housing.Failure = new RpcException(new Status(StatusCode.Cancelled, "cancelled"));
        }

        OperationCanceledException error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadAsync(source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Single(_housing.Calls);
    }
}
