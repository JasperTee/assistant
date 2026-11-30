namespace Housing.Domain.Billing.ValueObjects;

/// <summary>Money paid on an invoice: by the tenant (positive), or back to the tenant when the invoice is negative (ADR-30).</summary>
/// <param name="Id">The payment's id.</param>
/// <param name="Amount">The amount applied to this invoice; negative when the owner pays money back.</param>
/// <param name="PaidOn">The day it was paid.</param>
public sealed record Payment(Guid Id, decimal Amount, DateOnly PaidOn);
