namespace Assistant.Application.Housing;

/// <summary>The service's invoice figures and dates for display to the owner.</summary>
public sealed record InvoiceView(
    string Number, int Year, int Month, InvoiceStatus Status,
    decimal Total, decimal Paid, decimal Balance, DateOnly? IssuedOn, DateOnly? DueOn);
