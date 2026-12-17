namespace Assistant.Application.Housing;

/// <summary>Resolved by the trusted host after authentication. Never bind this record to a request body.</summary>
public sealed record InvoiceAccess(Guid HousingOwnerId, bool CanReadInvoices);
