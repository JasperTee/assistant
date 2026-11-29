namespace Housing.Domain.Invoices;

/// <summary>Money received against an invoice.</summary>
/// <param name="Id">The payment's id.</param>
/// <param name="AmountVnd">The amount applied to this invoice.</param>
/// <param name="PaidOn">The day it was recorded.</param>
/// <param name="FromDeposit">True when it came from the deposit at move-out.</param>
public sealed record Payment(Guid Id, decimal AmountVnd, DateOnly PaidOn, bool FromDeposit);
