namespace Housing.Application.Workflows;

/// <summary>One problem a workflow found while checking its steps (ADR-42).</summary>
/// <param name="Where">Where it is, such as "AT1_P3" or "AT1_P3 ELEC".</param>
/// <param name="Error">The rule broken, such as 325 (a meter with no new reading).</param>
/// <param name="Message">The facts, such as the meter's last reading.</param>
public sealed record WorkflowProblem(string Where, HousingError Error, string Message);

/// <summary>
/// One line the owner gives for a room when an area is billed (ADR-42): for a metered type, the meter's new reading; for another
/// type, an amount put on the room's tab, such as a repair.
/// </summary>
/// <param name="ChargeType">The charge type's code, such as "ELEC" or "REPAIR".</param>
/// <param name="Value">The new reading (a whole number), or the amount (null for the room's own amount or the type's price).</param>
/// <param name="Note">For an amount, a note printed on the invoice, such as "new tap"; null for none.</param>
public sealed record BillLine(string ChargeType, decimal? Value, string? Note = null);

/// <summary>Where every room with a lease in force stands after billing its area for a period (ADR-42), by full room code in code order.</summary>
/// <param name="Drafts">The rooms' drafts for the period: made now from the data given, or made earlier and sent again unchanged.</param>
/// <param name="AlreadyIssued">The rooms whose invoice for the period is already issued, such as a move-in invoice, with that invoice.</param>
/// <param name="NoData">The rooms no data was given for and that have no invoice for the period yet; not an error.</param>
public sealed record AreaBill(
    IReadOnlyDictionary<string, Invoice> Drafts,
    IReadOnlyDictionary<string, Invoice> AlreadyIssued,
    IReadOnlyList<string> NoData);

/// <summary>What one purge deleted (ADR-43).</summary>
/// <param name="Invoices">Invoices paid in full or voided whose period ended more than two years ago.</param>
/// <param name="Rooms">Rooms removed more than two years ago.</param>
/// <param name="Areas">Areas removed more than two years ago.</param>
/// <param name="Tenants">Tenants gone for more than two years.</param>
/// <param name="Leases">Leases ended more than two years ago.</param>
/// <param name="Files">The paths of every copy of the deleted files (server, backup, cloud), for the app to delete at the same time.</param>
public sealed record Purge(int Invoices, int Rooms, int Areas, int Tenants, int Leases, IReadOnlyList<string> Files);
