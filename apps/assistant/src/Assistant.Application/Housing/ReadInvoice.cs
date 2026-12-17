using Assistant.Application.Ports;

namespace Assistant.Application.Housing;

/// <summary>Checks invoice access before validating and dispatching a single query.</summary>
public sealed class ReadInvoice(IInvoiceReader reader)
{
    public Task<InvoiceResult> ReadAsync(InvoiceAccess? access, string? number, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (access is not { CanReadInvoices: true } || access.HousingOwnerId == Guid.Empty)
        {
            return Task.FromResult<InvoiceResult>(new InvoiceResult.Failed(InvoiceFailure.Denied));
        }

        if (string.IsNullOrWhiteSpace(number))
        {
            return Task.FromResult<InvoiceResult>(new InvoiceResult.Failed(InvoiceFailure.InvalidInput));
        }

        return reader.GetAsync(access.HousingOwnerId, number.Trim(), cancellationToken);
    }
}
