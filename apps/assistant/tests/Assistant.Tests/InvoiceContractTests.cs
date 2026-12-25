using System.Text.Json;
using Housing.Contracts.V1;

namespace Assistant.Tests;

public class InvoiceContractTests
{
    private static readonly Invoice SampleInvoice = new Invoice("INV-017", 2026, 1, InvoiceStatus.Issued,
        120.13m, 20.10m, 100.03m, new DateOnly(2026, 1, 4), null);

    private static string[] Samples(string name) =>
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

    [Fact]
    public void Read_ValidRequests_RoundTripsOnlyNumber()
    {
        foreach (string raw in Samples("requests.jsonl"))
        {
            GetInvoiceRequest request = GetInvoiceRequest.FromJson(raw);
            Assert.Equal(JsonElement.Parse(raw).GetProperty("number").GetString(), request.Number);
            Assert.True(JsonElement.DeepEquals(JsonElement.Parse(raw), JsonElement.Parse(request.ToJson())));
        }
    }

    [Fact]
    public void Read_ValidInvoices_PreservesExactValuesAndOptionalDates()
    {
        Invoice[] expected =
        [
            SampleInvoice,
            new Invoice("2026-12-001", 2026, 12, InvoiceStatus.Issued, -125.25m, -25m, -100.25m, null, null),
            new Invoice("INV-019", 2024, 2, InvoiceStatus.Voided, decimal.MaxValue, 0.0000000000000000000000000001m,
                decimal.MinValue, null, new DateOnly(2024, 2, 29)),
            new Invoice("INV-020", 1, 1, InvoiceStatus.Issued, 0m, 0m, -0.0000000000000000000000000001m,
                DateOnly.MinValue, DateOnly.MaxValue),
        ];
        string[] samples = Samples("invoices.jsonl");
        Assert.Equal(expected.Length, samples.Length);
        for (int index = 0; index < samples.Length; index++)
        {
            Invoice invoice = Invoice.FromJson(samples[index]);
            Assert.Equal(expected[index], invoice);
            Assert.True(JsonElement.DeepEquals(JsonElement.Parse(samples[index]), JsonElement.Parse(invoice.ToJson())));
        }

        string redundant = samples[2].Replace("335\"", "335.00\"", StringComparison.Ordinal);
        Assert.Equal(expected[2], Invoice.FromJson(redundant));
    }

    [Fact]
    public void Read_InvalidPayloads_RejectsWithoutEchoingInput()
    {
        foreach (string raw in Samples("rejected-requests.txt"))
        {
            Assert.Equal(new FormatException().Message, Assert.Throws<FormatException>(() => GetInvoiceRequest.FromJson(raw)).Message);
        }

        foreach (string raw in Samples("rejected-invoices.txt"))
        {
            Assert.Equal(new FormatException().Message, Assert.Throws<FormatException>(() => Invoice.FromJson(raw)).Message);
        }
    }

    [Fact]
    public void Write_InvalidValues_RejectsBeforeReturningJson()
    {
        Invoice invoice = SampleInvoice;
        Assert.Throws<FormatException>(() => new GetInvoiceRequest(" ").ToJson());
        Assert.Throws<FormatException>(() => (invoice with { Month = 0 }).ToJson());
        Assert.Throws<FormatException>(() => (invoice with { Status = (InvoiceStatus)99 }).ToJson());
    }
}
