namespace TelegramApp.Application;

/// <summary>
/// What the app says itself, in English, one line each; <see cref="Words"/> says it in the owner's language. {0}, {1} and so on are codes,
/// names, amounts and days, which code fills in.
/// </summary>
public static class FixedWords
{
    /// <summary>The answer to /start.</summary>
    public const string Greeting = "Hello. I look after your rented rooms. Write to me in your own words, send /status to see whether everything is running, or /workbook to save what you typed in the workbook.";

    /// <summary>Housing answers.</summary>
    public const string Running = "Everything is running.";

    /// <summary>Housing does not answer.</summary>
    public const string HousingDown = "I am running, but the housing service does not answer.";

    /// <summary>What the LLM has cost this month, and the limit.</summary>
    public const string Spent = "The LLM has used {0} of this month's limit of {1}.";

    /// <summary>The LLM has nearly reached the limit.</summary>
    public const string LimitNear = "Please note: the LLM has used {0} of this month's limit of {1}. At the limit I stop understanding free text until next month; /status still works.";

    /// <summary>The LLM has reached the limit.</summary>
    public const string LimitReached = "This month's limit for the LLM is reached, so I cannot understand free text until next month. /status still works.";

    /// <summary>A photo, a sticker, a file.</summary>
    public const string TextOnly = "I can only read text for now.";

    /// <summary>The LLM had no answer.</summary>
    public const string NotUnderstood = "I did not understand that. Please say it another way.";

    /// <summary>Something broke.</summary>
    public const string Failed = "Something went wrong. Please try again in a moment.";

    /// <summary>The workbook is not in its folder.</summary>
    public const string WorkbookMissing = "The workbook is not in its folder. Put housing.xlsx back there, then ask me again.";

    /// <summary>The workbook is open in Excel.</summary>
    public const string WorkbookOpen = "The workbook is open in Excel. Close it, then ask me again.";

    /// <summary>Nothing in the workbook to save.</summary>
    public const string NothingToSave = "There is nothing new to save.";

    /// <summary>The workbook was written again.</summary>
    public const string WorkbookWritten = "The workbook now shows everything that is saved.";

    /// <summary>Something typed cannot be saved yet, so the workbook was left as it is.</summary>
    public const string WorkbookOtherSheets =
        "I left the workbook as it is, so nothing you typed is lost: ID details on the owner's and tenants' sheets are saved only with an ID card or a new lease, and none came with them.";

    /// <summary>Before the problems.</summary>
    public const string WorkbookProblems = "Please fix these in the workbook, then ask me again:";

    /// <summary>Before the changes, with how many.</summary>
    public const string WorkbookChanges = "I found {0} change(s) in the workbook. Press Save to save them all.";

    /// <summary>Before the removals, with how many.</summary>
    public const string WorkbookRemovals = "To remove ({0}):";

    /// <summary>Before the other changes, with how many.</summary>
    public const string WorkbookOthers = "To add or change ({0}):";

    /// <summary>The button under the changes.</summary>
    public const string Save = "Save";

    /// <summary>Changes saved, with how many.</summary>
    public const string Saved = "Saved {0} change(s).";

    /// <summary>A change refused, with how many were saved of how many.</summary>
    public const string Refused = "Saved {0} of {1} change(s). The housing service refused the next one, so it and the ones after it are not saved:";

    /// <summary>The housing service's reason.</summary>
    public const string Reason = "Its reason, in English: {0}";

    /// <summary>A button of an older list, or of one from before a restart.</summary>
    public const string ListOld = "That list is no longer current. Ask me to read the workbook again.";

    /// <summary>The workbook changed after the list.</summary>
    public const string ChangedSince = "The workbook changed after I listed the changes, so nothing was saved. Ask me to read it again.";

    /// <summary>A cell that must be filled: the sheet, the row and the column.</summary>
    public const string ProblemMissing = "{0}, row {1}: please fill in \"{2}\".";

    /// <summary>A word, number or day not understood: the sheet, the row, the column and what is in it.</summary>
    public const string ProblemNotUnderstood = "{0}, row {1}, \"{2}\": I do not understand \"{3}\".";

    /// <summary>A value the housing service cannot change: the sheet, the row and the column.</summary>
    public const string ProblemFixed = "{0}, row {1}, \"{2}\": this cannot be changed from the workbook yet.";

    /// <summary>A day removed cleared: the sheet, the row and the column.</summary>
    public const string ProblemUndo = "{0}, row {1}, \"{2}\": a removal cannot be undone.";

    /// <summary>The same key twice: the sheet, the row and the earlier row.</summary>
    public const string ProblemTwice = "{0}, row {1}: the same as row {2}.";

    /// <summary>The owner's sheet lacks a detail: the sheet and the detail.</summary>
    public const string ProblemOwner = "{0}: please fill in \"{1}\".";

    /// <summary>Add the owner: last name, first name, phone.</summary>
    public const string AddOwner = "Add the owner {0} {1}, phone {2}";

    /// <summary>Rename the owner: last name, first name.</summary>
    public const string RenameOwner = "The owner's name: {0} {1}";

    /// <summary>A contact of the owner: what it is, its value.</summary>
    public const string SetOwnerContact = "The owner's {0}: {1}";

    /// <summary>Remove a contact of the owner: what it is, its value.</summary>
    public const string RemoveOwnerContact = "The owner's {0} {1}";

    /// <summary>Add an area: code, name, address, collection day, days to pay.</summary>
    public const string AddArea = "Area {0}: {1}, {2}, collection day {3}, {4} day(s) to pay";

    /// <summary>Rename an area: code, name.</summary>
    public const string RenameArea = "Area {0}: new name {1}";

    /// <summary>Change an area's code: code, new code.</summary>
    public const string ChangeAreaCode = "Area {0}: new code {1}";

    /// <summary>Remove an area: code, day.</summary>
    public const string RemoveArea = "Area {0}, from {1}";

    /// <summary>Add a charge type: area, code, name, method.</summary>
    public const string AddChargeType = "Area {0}, charge {1}: {2}, {3}";

    /// <summary>Rename a charge type: area, code, name.</summary>
    public const string RenameChargeType = "Area {0}, charge {1}: new name {2}";

    /// <summary>Change a charge type's code: area, code, new code.</summary>
    public const string ChangeChargeTypeCode = "Area {0}, charge {1}: new code {2}";

    /// <summary>Change a charge type's price: area, code, price.</summary>
    public const string ChangePrice = "Area {0}, charge {1}: price {2}";

    /// <summary>Take a charge type's price away: area, code.</summary>
    public const string ClearPrice = "Area {0}, charge {1}: no set price";

    /// <summary>Limit a charge type: area, code, kinds of room.</summary>
    public const string LimitChargeType = "Area {0}, charge {1}: only for {2}";

    /// <summary>A charge type for every kind of room: area, code.</summary>
    public const string ForEveryKind = "Area {0}, charge {1}: for every kind of room";

    /// <summary>Remove a charge type: area, code.</summary>
    public const string RemoveChargeType = "Area {0}, charge {1}";

    /// <summary>Add a room: full code, name, kind.</summary>
    public const string AddRoom = "Room {0}: {1}, {2}";

    /// <summary>Rename a room: full code, name.</summary>
    public const string RenameRoom = "Room {0}: new name {1}";

    /// <summary>Change a room's code: full code, new code.</summary>
    public const string ChangeRoomCode = "Room {0}: new code {1}";

    /// <summary>Change a room's kind: full code, kind.</summary>
    public const string ChangeRoomKind = "Room {0}: now {1}";

    /// <summary>Remove a room: full code, day.</summary>
    public const string RemoveRoom = "Room {0}, from {1}";

    /// <summary>A room's own price: full code, charge type, price.</summary>
    public const string SetRoomPrice = "Room {0}, charge {1}: own price {2}";

    /// <summary>Remove a room's own price: full code, charge type.</summary>
    public const string RemoveRoomPrice = "Room {0}, charge {1}: its own price";

    /// <summary>Add a meter: full code, charge type, day, start value.</summary>
    public const string AddMeter = "Room {0}: {1} meter from {2}, starting at {3}";

    /// <summary>A meter behind another room's: full code, charge type, the main room.</summary>
    public const string PutMeterBehind = "Room {0}, {1} meter: behind the one of room {2}";

    /// <summary>A meter behind none any more: full code, charge type.</summary>
    public const string MeterBehindNone = "Room {0}, {1} meter: behind none";

    /// <summary>Remove a meter: full code, charge type, day installed.</summary>
    public const string RemoveMeter = "Room {0}: {1} meter installed on {2}";

    /// <summary>Record a reading: full code, charge type, value, day.</summary>
    public const string RecordReading = "Room {0}, {1}: reading {2} on {3}";

    /// <summary>Correct a meter's last reading: full code, charge type, day, value.</summary>
    public const string CorrectReading = "Room {0}, {1}: the reading on {2} is now {3}";

    /// <summary>Remove a meter's last reading: full code, charge type, value, day.</summary>
    public const string RemoveReading = "Room {0}, {1}, reading {2} on {3}";

    /// <summary>Add a tenant: code, last name, first name.</summary>
    public const string AddTenant = "Tenant {0}: {1} {2}";

    /// <summary>Rename a tenant: code, last name, first name.</summary>
    public const string RenameTenant = "Tenant {0}: new name {1} {2}";

    /// <summary>One of a tenant's contacts: code, its heading, the value.</summary>
    public const string SetTenantContact = "Tenant {0}, {1}: {2}";

    /// <summary>Remove one of a tenant's contacts: code, its heading, the value.</summary>
    public const string RemoveTenantContact = "Tenant {0}, {1} {2}";

    /// <summary>Remove a tenant: code, last name, first name.</summary>
    public const string RemoveTenant = "Tenant {0} ({1} {2})";

    /// <summary>End a lease: number, day, reason.</summary>
    public const string EndLease = "Lease {0}: ended on {1}, {2}";

    /// <summary>A tenant moves in: code, full code of the room.</summary>
    public const string MoveIn = "Tenant {0} moves into {1}";

    /// <summary>A tenant moves out: code, full code of the room.</summary>
    public const string MoveOut = "Tenant {0} moves out of {1}";

    /// <summary>A tenant moves to another room: code, the room left, the room moved into.</summary>
    public const string MoveTo = "Tenant {0} moves from {1} to {2}";

    /// <summary>Add an ID card: code of its holder, its number.</summary>
    public const string AddCard = "Tenant {0}: ID card {1}";

    /// <summary>Remove an ID card: code of its holder, its number as shown.</summary>
    public const string RemoveCard = "Tenant {0}, ID card {1}";

    /// <summary>Add a residence registration: code of its holder, start, expiry.</summary>
    public const string AddRegistration = "Tenant {0}: residence registration from {1} to {2}";

    /// <summary>Remove a residence registration: code of its holder, start, expiry.</summary>
    public const string RemoveRegistration = "Tenant {0}, residence registration from {1} to {2}";

    /// <summary>A reading that is not among the meter's last ones: sheet, room, charge type, day.</summary>
    public const string ProblemNotLast = "{0}: room {1}, {2}, the reading on {3}: only a meter's last readings can be removed or changed.";

    /// <summary>A lease taken off its sheet: sheet, number.</summary>
    public const string ProblemLeaseGone = "{0}: lease {1} cannot be removed; type the day it ended instead.";

    /// <summary>A code no tenant has: sheet, row, column, the code.</summary>
    public const string ProblemNoTenant = "{0}, row {1}, \"{2}\": no tenant has the code \"{3}\".";

    /// <summary>A new lease recorded as it is, at the first setup: number, signers' codes, room.</summary>
    public const string SignLease = "Lease {0}: {1} signed for {2}, recorded as it is";

    /// <summary>A new lease that takes its tenants in: number, signers' codes, room, signing day, deposit, the meters' start.</summary>
    public const string TakeIn = "Lease {0}: {1} move into {2} on {3}, with the deposit {4} and the move-in invoice; the meters start at {5}";

    /// <summary>A new lease row with its end typed: sheet, row.</summary>
    public const string ProblemNewLeaseEnded = "{0}, row {1}: save the new lease first, then type the day it ended.";

    /// <summary>A meter read after a new lease was signed: sheet, row, room, charge type, the reading's day.</summary>
    public const string ProblemReadAfter = "{0}, row {1}: room {2}, {3} was last read on {4}, after the lease was signed. Fix the signing day or remove that reading.";

    /// <summary>A detail a lease needs of one who signs it: sheet, lease number, the detail's heading, the code of the person.</summary>
    public const string ProblemParty = "{0}: lease {1} needs the \"{2}\" of {3}.";

    /// <summary>An ID detail not understood: sheet, the code of the person, the detail's heading, the value.</summary>
    public const string ProblemDetail = "{0}, {1}, \"{2}\": I do not understand \"{3}\".";

    /// <summary>Before turning the move-in rule on, under its button.</summary>
    public const string MoveInsAskOn =
        "Once the move-in rule is on, each new lease you save from the workbook moves its tenants in on its signing day: the deposit goes on their bill, the move-in invoice is made and the meters start at the room's latest readings. Until then a new lease is only recorded. Have you entered all your existing leases?";

    /// <summary>Before turning the move-in rule off, under its button.</summary>
    public const string MoveInsAskOff =
        "While the move-in rule is off, a new lease you save from the workbook is only recorded, without a deposit or a move-in invoice, as when you first entered your data. Turn it on again once you are done.";

    /// <summary>The button that turns the move-in rule on.</summary>
    public const string TurnOn = "Turn on";

    /// <summary>The button that turns the move-in rule off.</summary>
    public const string TurnOff = "Turn off";

    /// <summary>The move-in rule is turned on.</summary>
    public const string MoveInsTurnedOn = "The move-in rule is on: from now on a new lease you save moves its tenants in.";

    /// <summary>The move-in rule is turned off.</summary>
    public const string MoveInsTurnedOff = "The move-in rule is off: a new lease you save is only recorded. Ask me to turn it on again once you are done.";

    /// <summary>Asked to turn on a rule that is on.</summary>
    public const string MoveInsAlreadyOn = "The move-in rule is already on.";

    /// <summary>Asked to turn off a rule that is off.</summary>
    public const string MoveInsAlreadyOff = "The move-in rule is already off: a new lease you save is only recorded.";

    /// <summary>Asked to turn the rule on before the owner is saved.</summary>
    public const string MoveInsNoOwner = "Save your own details from the owner's sheet first, then ask me again.";

    /// <summary>A move-in rule button that is not the last one offered.</summary>
    public const string MoveInsOld = "That question is no longer current. Ask me again to turn the move-in rule on or off.";

    /// <summary>The first line of a draft shown in chat.</summary>
    public const string DraftHeader = "{0}, invoice for {1}/{2}, not issued yet:";

    /// <summary>The first line of a move-in draft.</summary>
    public const string DraftMoveInHeader = "{0}, move-in invoice from {1}, not issued yet:";

    /// <summary>A metered line: the charge, the readings, usage, unit, unit price, amount.</summary>
    public const string ItemMetered = "{0} ({1}): {2} {3} x {4} = {5}";

    /// <summary>A line for some days: the charge, from, to, quantity, unit, unit price, amount.</summary>
    public const string ItemDays = "{0}, {1} to {2}: {3} {4} x {5} = {6}";

    /// <summary>A line with a note: the charge, the note, the amount.</summary>
    public const string ItemNoted = "{0} ({1}): {2}";

    /// <summary>A line with only an amount.</summary>
    public const string ItemPlain = "{0}: {1}";

    /// <summary>The last line of a draft.</summary>
    public const string DraftTotal = "Total: {0}";

    /// <summary>Under the drafts, before the Issue button.</summary>
    public const string DraftsAsk = "Press Issue to issue the {0} invoice(s) above as they are. To change one, send the right reading or the charge, and I show it again.";

    /// <summary>Asked for the drafts, there are none.</summary>
    public const string NoDrafts = "There is no invoice waiting to be issued.";

    /// <summary>Let rooms still without their readings.</summary>
    public const string StillWaiting = "Still waiting for readings: {0}.";

    /// <summary>A room code that names no room in use.</summary>
    public const string ProblemNoRoom = "There is no room {0} in use.";

    /// <summary>A charge type the room's area does not have, or a meter the room does not read.</summary>
    public const string ProblemNoMeter = "{0} has no {1} meter in use.";

    /// <summary>A charge type the area does not have.</summary>
    public const string ProblemNoChargeType = "The area of {0} has no charge type {1}.";

    /// <summary>A reading that is not a whole number.</summary>
    public const string ProblemReading = "{0} {1}: \"{2}\" is not a whole number.";

    /// <summary>An amount that is not a number.</summary>
    public const string ProblemAmount = "{0} {1}: \"{2}\" is not an amount.";

    /// <summary>The housing service refused; nothing more was saved.</summary>
    public const string BillRefused = "The housing service refused, so nothing more was saved. Its reason, in English: {0}";

    /// <summary>A charge put on a room's tab.</summary>
    public const string ChargeAdded = "Put on the tab of {0}: {1}, {2}; it goes on the room's next invoice.";

    /// <summary>The Issue button.</summary>
    public const string Issue = "Issue";

    /// <summary>An invoice issued: room, number, total, due day.</summary>
    public const string IssuedLine = "{0}: invoice {1}, {2}, due on {3}";

    /// <summary>Before the invoices issued.</summary>
    public const string IssuedHeader = "Issued {0} invoice(s):";

    /// <summary>A draft changed since it was shown.</summary>
    public const string DraftsChanged = "An invoice changed since I showed it, so nothing was issued. Here they are as they are now:";

    /// <summary>An Issue button that is not the last one offered.</summary>
    public const string DraftsOld = "That list is no longer current. Ask me for the invoices waiting to be issued.";

    /// <summary>Before anything about bills, while the owner is not saved.</summary>
    public const string BillNoOwner = "Save your own details from the owner's sheet first, then send the readings again.";

    /// <summary>What the bot says first on an area's collection day.</summary>
    public const string CollectionDay = "Today is collection day in {0}. Send me the meter readings of {1}.";

    /// <summary>On an invoice's image, under the area's name.</summary>
    public const string ImageRoom = "Room {0}, invoice {1}";

    /// <summary>On an invoice's image: the day it was issued and the day it is due.</summary>
    public const string ImageDays = "Issued on {0}, due on {1}";

    /// <summary>An image that could not be made or sent.</summary>
    public const string ImageFailed = "I could not make or send the image of invoice {0}. Ask me to send it again.";

    /// <summary>Asked for an invoice that is not issued.</summary>
    public const string NoInvoice = "There is no issued invoice {0}.";

    /// <summary>A payment read back: the room, the amount and the day.</summary>
    public const string PaymentHeader = "{0} paid {1} on {2}:";

    /// <summary>Money paid back to a tenant, read back: the room, the amount and the day.</summary>
    public const string PaymentBackHeader = "Paid back to {0}: {1} on {2}:";

    /// <summary>What a payment gives one invoice, and its balance after.</summary>
    public const string PaymentPart = "Invoice {0}: {1}; balance after it: {2}";

    /// <summary>What is paid beyond the invoices, put on the tab.</summary>
    public const string PaymentRest = "{0} beyond the invoices goes on the tab of {1} as {2}: {3}, for its next invoice.";

    /// <summary>What is paid beyond the invoices, before the owner names its charge type: the room, the rest, and the types to choose from.</summary>
    public const string PaymentRestAsk = "{0} gets {1} more than its invoices. Tell me which charge type to put it on the tab as: {2}.";

    /// <summary>Under a payment read back.</summary>
    public const string PaymentAsk = "Press Record to record it.";

    /// <summary>The button that records a payment.</summary>
    public const string Record = "Record";

    /// <summary>A payment recorded.</summary>
    public const string PaymentRecorded = "Recorded.";

    /// <summary>A balance changed since the payment was read back.</summary>
    public const string PaymentChanged = "A balance changed since I read the payment back, so nothing was recorded. Send the payment again.";

    /// <summary>An older Record button, or one already pressed.</summary>
    public const string PaymentOld = "That payment is not the latest one I read back; nothing was recorded.";

    /// <summary>A payment amount that cannot be read.</summary>
    public const string ProblemPayment = "{0}: a payment of {1} cannot be recorded; send it in digits.";

    /// <summary>An invoice not paid in full, not yet due.</summary>
    public const string UnpaidLine = "{0}: invoice {1}, {2} owed, due on {3}";

    /// <summary>An invoice past its due day.</summary>
    public const string LateLine = "{0}: invoice {1}, {2} owed, {3} day(s) late";

    /// <summary>Money the owner still has to give back.</summary>
    public const string OwedBackLine = "{0}: invoice {1}, {2} to give back";

    /// <summary>The total owed.</summary>
    public const string UnpaidTotal = "Owed in all: {0}";

    /// <summary>Nothing is owed.</summary>
    public const string NothingUnpaid = "Every invoice is paid.";

    /// <summary>Nothing is late.</summary>
    public const string NothingLate = "Nobody is late.";

    /// <summary>All of them.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Greeting, Running, HousingDown, Spent, LimitNear, LimitReached, TextOnly, NotUnderstood, Failed,
        WorkbookMissing, WorkbookOpen, NothingToSave, WorkbookWritten, WorkbookOtherSheets, WorkbookProblems, WorkbookChanges, WorkbookRemovals,
        WorkbookOthers, Save, Saved, Refused, Reason, ListOld, ChangedSince,
        ProblemMissing, ProblemNotUnderstood, ProblemFixed, ProblemUndo, ProblemTwice, ProblemOwner,
        AddOwner, RenameOwner, SetOwnerContact, RemoveOwnerContact,
        AddArea, RenameArea, ChangeAreaCode, RemoveArea,
        AddChargeType, RenameChargeType, ChangeChargeTypeCode, ChangePrice, ClearPrice, LimitChargeType, ForEveryKind, RemoveChargeType,
        AddRoom, RenameRoom, ChangeRoomCode, ChangeRoomKind, RemoveRoom, SetRoomPrice, RemoveRoomPrice,
        AddMeter, PutMeterBehind, MeterBehindNone, RemoveMeter,
        RecordReading, CorrectReading, RemoveReading, AddTenant, RenameTenant, SetTenantContact, RemoveTenantContact, RemoveTenant, EndLease,
        MoveIn, MoveOut, MoveTo, AddCard, RemoveCard, AddRegistration, RemoveRegistration, ProblemNotLast, ProblemLeaseGone, ProblemNoTenant,
        SignLease, TakeIn, ProblemNewLeaseEnded, ProblemReadAfter, ProblemParty, ProblemDetail,
        MoveInsAskOn, MoveInsAskOff, TurnOn, TurnOff, MoveInsTurnedOn, MoveInsTurnedOff, MoveInsAlreadyOn, MoveInsAlreadyOff, MoveInsNoOwner, MoveInsOld,
        DraftHeader, DraftMoveInHeader, ItemMetered, ItemDays, ItemNoted, ItemPlain, DraftTotal, DraftsAsk, NoDrafts, StillWaiting,
        ProblemNoRoom, ProblemNoMeter, ProblemNoChargeType, ProblemReading, ProblemAmount, BillRefused, ChargeAdded, Issue, IssuedLine,
        IssuedHeader, DraftsChanged, DraftsOld, BillNoOwner, CollectionDay, ImageRoom, ImageDays, ImageFailed, NoInvoice, PaymentHeader, PaymentBackHeader, PaymentPart, PaymentRest, PaymentRestAsk, PaymentAsk, Record, PaymentRecorded, PaymentChanged, PaymentOld, ProblemPayment, UnpaidLine, LateLine, OwedBackLine, UnpaidTotal, NothingUnpaid, NothingLate,
    ];
}
