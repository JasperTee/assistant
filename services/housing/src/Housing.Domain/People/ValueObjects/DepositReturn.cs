namespace Housing.Domain.People.ValueObjects;

/// <summary>The part of a deposit given back to the tenant at move-out (ADR-18).</summary>
/// <param name="Amount">The amount given back; 0 if the deposit went to unpaid invoices.</param>
/// <param name="ReturnedOn">The day it was given back.</param>
public sealed record DepositReturn(decimal Amount, DateOnly ReturnedOn);
