using System.Globalization;
using Assistant.Application.Housing;
using Housing.Contracts.V1;

namespace Assistant.Telegram;

internal static class InvoiceText
{
    public const string Usage = "Use /invoice followed by one invoice number.";

    public static string? Render(InvoiceResult result) => result switch
    {
        InvoiceResult.Found found => Format(found.Invoice),
        InvoiceResult.Failed { Reason: InvoiceFailure.Denied } => null,
        InvoiceResult.Failed { Reason: InvoiceFailure.InvalidInput } => Usage,
        InvoiceResult.Failed { Reason: InvoiceFailure.NotFound } => "Invoice not found.",
        InvoiceResult.Failed { Reason: InvoiceFailure.Unavailable } => "Housing is unavailable.",
        _ => "Unable to read the invoice.",
    };

    private static string Format(Invoice invoice)
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"""
            Invoice: {invoice.Number}
            Status: {invoice.Status}
            Period: {invoice.Year:D4}-{invoice.Month:D2}
            Total: {invoice.Total}
            Paid: {invoice.Paid}
            Balance: {invoice.Balance}
            """);

        if (invoice.IssuedOn is { } issued)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"\nIssued on: {issued:yyyy-MM-dd}");
        }

        if (invoice.DueOn is { } due)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"\nDue on: {due:yyyy-MM-dd}");
        }

        return text;
    }
}
