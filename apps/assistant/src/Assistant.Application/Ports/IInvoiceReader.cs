using Assistant.Application.Housing;

namespace Assistant.Application.Ports;

/// <summary>Reads one numbered invoice within the authorized owner's scope.</summary>
public interface IInvoiceReader
{
    Task<InvoiceResult> GetAsync(Guid ownerId, string number, CancellationToken cancellationToken);
}
