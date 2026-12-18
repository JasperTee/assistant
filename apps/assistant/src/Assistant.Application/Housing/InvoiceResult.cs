using Housing.Contracts.V1;

namespace Assistant.Application.Housing;

/// <summary>A complete view or a classified failure with the service's ordered rule violations.</summary>
public abstract record InvoiceResult
{
    private InvoiceResult() { }

    public sealed record Found(Invoice Invoice) : InvoiceResult;

    public sealed record Failed(InvoiceFailure Reason, int? RuleCode, IReadOnlyList<InvoiceViolation> Violations) : InvoiceResult
    {
        public Failed(InvoiceFailure reason) : this(reason, null, []) { }
    }
}
