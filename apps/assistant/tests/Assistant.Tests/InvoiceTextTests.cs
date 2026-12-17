using System.Globalization;
using Assistant.Telegram;
using Grpc.Core;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Wire = Housing.Api.Contracts;

namespace Assistant.Tests;

public class InvoiceTextTests
{
    private readonly RecordingCallInvoker _housing = new RecordingCallInvoker();

    private async Task<string?> ReplyAsync()
    {
        const long OwnerId = 101;
        InvoiceAccess access = new InvoiceAccess(Guid.CreateVersion7(), true);
        InvoiceCommand command = new InvoiceCommand(OwnerId, access, new ReadInvoice(new GrpcInvoiceReader(_housing)));
        Message message = new Message
        {
            Chat = new Chat { Id = OwnerId, Type = ChatType.Private },
            From = new User { Id = OwnerId, FirstName = "Owner" },
            Text = "/invoice " + RecordingCallInvoker.Number,
        };

        InvoiceReply? reply = await command.HandleAsync(new Update { Message = message }, CancellationToken.None);

        Assert.Single(_housing.Calls);
        return reply?.Text;
    }

    [Fact]
    public async Task Render_IssuedInvoice_ExactFiguresAndDatesAcrossCultures()
    {
        _housing.Reply.Month = 3;
        _housing.Reply.Balance = "-100.25000000000000000000000001";
        _housing.Reply.IssuedOn = "2026-03-01";
        _housing.Reply.DueOn = "2026-03-10";
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");

            string? reply = await ReplyAsync();

            Assert.Equal("""
                Invoice: 2026-12-001
                Status: Issued
                Period: 2026-03
                Total: -125.25
                Paid: -25
                Balance: -100.25000000000000000000000001
                Issued on: 2026-03-01
                Due on: 2026-03-10
                """, reply);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData(null, null, "")]
    [InlineData("2026-12-01", null, "\nIssued on: 2026-12-01")]
    [InlineData(null, "2026-12-10", "\nDue on: 2026-12-10")]
    public async Task Render_VoidedInvoice_ShowsOnlyPresentDates(string? issued, string? due, string suffix)
    {
        _housing.Reply.Status = Wire.InvoiceStatus.Voided;
        if (issued is not null)
        {
            _housing.Reply.IssuedOn = issued;
        }

        if (due is not null)
        {
            _housing.Reply.DueOn = due;
        }

        string? reply = await ReplyAsync();

        Assert.Equal("""
            Invoice: 2026-12-001
            Status: Voided
            Period: 2026-12
            Total: -125.25
            Paid: -25
            Balance: -100.25
            """ + suffix, reply);
    }

    [Theory]
    [InlineData(StatusCode.PermissionDenied, null)]
    [InlineData(StatusCode.Unauthenticated, null)]
    [InlineData(StatusCode.InvalidArgument, "Use /invoice followed by one invoice number.")]
    [InlineData(StatusCode.NotFound, "Invoice not found.")]
    [InlineData(StatusCode.Unavailable, "Housing is unavailable.")]
    [InlineData(StatusCode.DeadlineExceeded, "Housing is unavailable.")]
    [InlineData(StatusCode.FailedPrecondition, "Unable to read the invoice.")]
    [InlineData(StatusCode.Aborted, "Unable to read the invoice.")]
    [InlineData(StatusCode.Internal, "Unable to read the invoice.")]
    public async Task Render_ServiceFailure_HidesPrivateDetails(StatusCode status, string? expected)
    {
        _housing.Failure = new RpcException(new Status(status, "Private transport details"));

        Assert.Equal(expected, await ReplyAsync());
    }

    [Fact]
    public async Task Render_MismatchedInvoice_HidesAllFields()
    {
        _housing.Reply.Number = "2026-12-999";

        Assert.Equal("Unable to read the invoice.", await ReplyAsync());
    }
}
