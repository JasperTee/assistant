using System.Globalization;
using Assistant.Application.Housing;
using Assistant.Application.Ports;
using Grpc.Core;
using Housing.Contracts.V1;
using Wire = Housing.Api.Contracts;

namespace Assistant.Infrastructure.Housing;

/// <summary>Maps one Housing v1 invoice without exporting the owner's other data.</summary>
public sealed class GrpcInvoiceReader(CallInvoker invoker) : IInvoiceReader
{
    private readonly Wire.Queries.QueriesClient _queries = new Wire.Queries.QueriesClient(invoker);

    public async Task<InvoiceResult> GetAsync(Guid ownerId, string number, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Metadata headers = new Metadata { { "owner-id", ownerId.ToString("D") } };
        try
        {
            using AsyncUnaryCall<Wire.Invoice> call = _queries.GetInvoiceAsync(
                new Wire.GetInvoiceRequest { Number = number }, headers, cancellationToken: cancellationToken);
            Wire.Invoice invoice = await call.ResponseAsync;
            cancellationToken.ThrowIfCancellationRequested();
            return Map(invoice, number);
        }
        catch (RpcException failure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return InvoiceErrors.From(failure);
        }
    }

    private static InvoiceResult Map(Wire.Invoice invoice, string number)
    {
        if (!invoice.HasNumber || invoice.Number != number
            || invoice.Year is < 1 or > 9999 || invoice.Month is < 1 or > 12
            || invoice.Status is not (Wire.InvoiceStatus.Issued or Wire.InvoiceStatus.Voided)
            || !Amount(invoice.Total, out decimal total)
            || !Amount(invoice.Paid, out decimal paid)
            || !Amount(invoice.Balance, out decimal balance)
            || !Day(invoice.HasIssuedOn, invoice.IssuedOn, out DateOnly? issuedOn)
            || !Day(invoice.HasDueOn, invoice.DueOn, out DateOnly? dueOn))
        {
            return new InvoiceResult.Failed(InvoiceFailure.InvalidResponse);
        }

        InvoiceStatus status = invoice.Status == Wire.InvoiceStatus.Issued ? InvoiceStatus.Issued : InvoiceStatus.Voided;
        return new InvoiceResult.Found(new Invoice(number, invoice.Year, invoice.Month, status, total, paid, balance, issuedOn, dueOn));
    }

    private static bool Amount(string text, out decimal value)
    {
        const NumberStyles Style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (!decimal.TryParse(text, Style, CultureInfo.InvariantCulture, out value) || text.Contains('\0'))
        {
            return false;
        }

        // TryParse can silently round a long fraction. Only redundant trailing zeros may be lost.
        int point = text.IndexOf('.');
        return point < 0 || text.AsSpan(point + 1).TrimEnd('0').Length <= value.Scale;
    }

    private static bool Day(bool present, string text, out DateOnly? value)
    {
        value = null;
        if (!present)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day))
        {
            return false;
        }

        value = day;
        return true;
    }
}
