namespace TelegramApp.Application.Ports;

/// <summary>
/// The month's bills in chat (APP-005, part 1): readings and the owner's charges are saved at once and the drafts they make are shown;
/// only issuing waits for the owner's button, and it issues exactly the drafts shown. A room is billed for the month after its last
/// issued invoice, whatever the day; each month is issued once.
/// </summary>
public interface IBilling
{
    /// <summary>The owner's rooms in use and the meters each one reads, for the LLM to name them, such as "AT1_P1: ELEC, WATER".</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>One line per room; empty before the owner is added.</returns>
    Task<string> RoomsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Save the readings and make each room's draft; a room that already has a draft has its readings corrected and its draft made
    /// again.
    /// </summary>
    /// <param name="readings">The readings, as the LLM read them; code checks each one.</param>
    /// <param name="readOn">The day the meters were read.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The drafts of the rooms read, the rooms still waiting, or the problems; nothing is saved while there is a problem.</returns>
    Task<DraftList> RecordAsync(IReadOnlyList<GivenReading> readings, DateOnly readOn, CancellationToken cancellationToken);

    /// <summary>Put a charge on a room's tab, such as a penalty; a draft the room has is made again with it.</summary>
    /// <param name="charge">The charge, as the LLM read it.</param>
    /// <param name="addedOn">The day it is added.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>What was done, the draft made again, or the problems.</returns>
    Task<DraftList> AddChargeAsync(GivenCharge charge, DateOnly addedOn, CancellationToken cancellationToken);

    /// <summary>What the bot says first on an area's collection day: which rooms to read.</summary>
    /// <param name="today">The day.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>One line for each area collected today that has rooms lived in; none on other days, or before the owner is added.</returns>
    Task<IReadOnlyList<Phrase>> CollectionDayAsync(DateOnly today, CancellationToken cancellationToken);

    /// <summary>Every draft not issued yet, the move-in ones too.</summary>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The drafts.</returns>
    Task<DraftList> DraftsAsync(CancellationToken cancellationToken);

    /// <summary>An issued invoice, to draw it again.</summary>
    /// <param name="numberOrRoom">The invoice's number, such as "2026-12-001", or a room's full code for its last issued invoice.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>What its image shows; null when there is no such issued invoice.</returns>
    Task<IssuedInvoice?> InvoiceAsync(string numberOrRoom, CancellationToken cancellationToken);

    /// <summary>Tell the housing service where an issued invoice's image is saved (ADR-52).</summary>
    /// <param name="number">The invoice's number.</param>
    /// <param name="image">Where its image is.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>A task that completes when it is kept.</returns>
    Task RecordImageAsync(string number, SavedImage image, CancellationToken cancellationToken);

    /// <summary>
    /// Work out a payment: the room's invoices it pays, oldest first; money paid back to the tenant goes to the invoices the owner owes.
    /// What is paid beyond them goes on the room's tab, as the charge type the owner names, for the next invoice. Nothing is saved.
    /// </summary>
    /// <param name="payment">What the owner said.</param>
    /// <param name="paidOn">The day it was paid.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The plan, to read back under a button; its problems, such as a rest whose charge type is not named yet.</returns>
    Task<PaymentPlan> PlanPaymentAsync(GivenPayment payment, DateOnly paidOn, CancellationToken cancellationToken);

    /// <summary>Record a payment as planned, unless a balance it pays changed since: then nothing is recorded.</summary>
    /// <param name="plan">The plan read back.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>What was recorded, or why not.</returns>
    Task<IReadOnlyList<Phrase>> PayAsync(PaymentPlan plan, CancellationToken cancellationToken);

    /// <summary>Who owes what: every issued invoice not paid in full, and what the owner still has to give back.</summary>
    /// <param name="lateOnly">Only the invoices past their due day.</param>
    /// <param name="today">The owner's today.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>One line per invoice, then the total owed; one line when there is none.</returns>
    Task<IReadOnlyList<Phrase>> UnpaidAsync(bool lateOnly, DateOnly today, CancellationToken cancellationToken);

    /// <summary>Issue the drafts shown, unless one of them changed or is gone since: then nothing is issued.</summary>
    /// <param name="drafts">The drafts as they were shown.</param>
    /// <param name="issuedOn">The day they are issued.</param>
    /// <param name="cancellationToken">Stops the call.</param>
    /// <returns>The invoices issued, or the drafts as they are now.</returns>
    Task<IssuedList> IssueAsync(IReadOnlyList<ShownDraft> drafts, DateOnly issuedOn, CancellationToken cancellationToken);
}

/// <summary>A reading the owner gave.</summary>
/// <param name="Room">The room's full code, such as "AT1_P1".</param>
/// <param name="ChargeType">The metered charge type's code, such as "ELEC".</param>
/// <param name="Value">The reading, as the LLM wrote it; code checks that it is a whole number.</param>
public sealed record GivenReading(string Room, string ChargeType, string Value);

/// <summary>A charge the owner puts on a room's tab.</summary>
/// <param name="Room">The room's full code.</param>
/// <param name="ChargeType">The charge type's code, such as "PENALTY".</param>
/// <param name="Amount">The amount, as the LLM wrote it, negative for a credit; null for the room's own amount or the type's price.</param>
/// <param name="Note">What it is for, or null.</param>
public sealed record GivenCharge(string Room, string ChargeType, string? Amount, string? Note);

/// <summary>A draft as the owner saw it.</summary>
/// <param name="Room">The room's full code.</param>
/// <param name="Year">The year its month starts in.</param>
/// <param name="Month">Its month.</param>
/// <param name="Lines">What it says, line by line: the room and month, each item, the total.</param>
/// <param name="Fingerprint">What tells whether it changed since.</param>
public sealed record ShownDraft(string Room, int Year, int Month, IReadOnlyList<Phrase> Lines, string Fingerprint);

/// <summary>What came of something the owner gave.</summary>
/// <param name="Problems">Why nothing was saved; empty when it was.</param>
/// <param name="Done">What was saved that no draft shows, such as a charge put on the tab.</param>
/// <param name="Drafts">The drafts to show, in room order.</param>
/// <param name="Waiting">Let rooms of the same areas still waiting for their readings.</param>
public sealed record DraftList(IReadOnlyList<Phrase> Problems, IReadOnlyList<Phrase> Done, IReadOnlyList<ShownDraft> Drafts, IReadOnlyList<string> Waiting);

/// <summary>What came of issuing.</summary>
/// <param name="Issued">One line per invoice issued: its room, number, total and due day; empty when nothing was issued.</param>
/// <param name="Again">When a draft changed or is gone since it was shown: the drafts as they are now; otherwise null.</param>
/// <param name="Invoices">The invoices issued, to draw.</param>
public sealed record IssuedList(IReadOnlyList<Phrase> Issued, DraftList? Again, IReadOnlyList<IssuedInvoice> Invoices);

/// <summary>A payment as the owner said it.</summary>
/// <param name="Room">The room's full code.</param>
/// <param name="Amount">The amount as written in digits; negative when the owner paid money back to the tenant.</param>
/// <param name="RestAs">The charge type code to put what is paid beyond the invoices on the tab as, when the owner named one.</param>
public sealed record GivenPayment(string Room, string Amount, string? RestAs = null);

/// <summary>A payment worked out, not saved.</summary>
/// <param name="Problems">Why it cannot be recorded as it is, or what the owner must say first; empty when it can.</param>
/// <param name="Lines">What it does, to read back: who paid what, each invoice paid, the rest on the tab.</param>
/// <param name="Room">The room's full code.</param>
/// <param name="PaidOn">The day it was paid.</param>
/// <param name="Parts">What goes to each invoice, with its balance before, to see that nothing changed.</param>
/// <param name="Rest">The charge put on the tab for what is paid beyond the invoices: its type code and amount (negative, a credit); null when none.</param>
public sealed record PaymentPlan(
    IReadOnlyList<Phrase> Problems, IReadOnlyList<Phrase> Lines, string Room, DateOnly PaidOn, IReadOnlyList<PaymentPart> Parts, (string Type, decimal Amount)? Rest);

/// <summary>What a payment gives one invoice.</summary>
/// <param name="Number">The invoice's number.</param>
/// <param name="Amount">What it gives: positive from the tenant, negative back to the tenant.</param>
/// <param name="Before">The invoice's balance when the plan was made.</param>
public sealed record PaymentPart(string Number, decimal Amount, decimal Before);

/// <summary>What the image of an issued invoice shows: no person's name or phone, no bank details (ADR-49, APP-001 G).</summary>
/// <param name="Number">Its number, such as "2026-12-001".</param>
/// <param name="Title">The area's name, as the owner wrote it.</param>
/// <param name="Lines">The room and number, the day it was issued and is due, each item, the total.</param>
public sealed record IssuedInvoice(string Number, string Title, IReadOnlyList<Phrase> Lines);
