# Requirements

What the assistant must do, as decided by the owner. The reasons behind each rule are in [decisions.md](decisions.md) (ADRs).

## Goal

A personal AI assistant on Telegram. A **Secretary** bot routes each request to **specialist bots**, and each specialist works through its own service (ADR-02, ADR-03). The first working version (MVP) is **monthly invoices for rented rooms** in the Housing area (ADR-08, ADR-11).

## Users

| Who | Now | Later |
| --- | --- | --- |
| Owner (landlord) | The only user; talks to the bots on Telegram | Several landlords; each sees only their own data (ADR-11) |
| Tenants | Do not use the bot; the owner sends them invoices | — |

## Areas

| Area | Bot | Status |
| --- | --- | --- |
| Rented rooms: areas, rooms, leases, residents, charge types, meters, invoices, payments | Housing | **MVP**: domain, database, small tasks, workflows and the gRPC API done; the Telegram app started |
| Routing requests to the right specialist | Secretary | After the MVP |
| Daily life: reminders, to-dos, calendar, deadlines, mail, files | Life | After the MVP |
| Spending, budgets, work shifts and pay | Finance | After the MVP |
| Markets and the economy (Python service) | Market | After the MVP |
| Study, science and career | Learning | Later |

## Housing (MVP)

Status: **use case** = rules, database, a use case and its gRPC call done and tested in `services/housing`; **next** = the Telegram app still to build: for now it talks with the owner in their language and says whether everything runs (ADR-56, ADR-58).

| ID | What the owner can do | Example | Status |
| --- | --- | --- | --- |
| HOUSE-01 | Keep rental areas (code, full name, address) and their rooms (code, full name, kind: room, kiosk, house or annex); the owner and the app use the codes, such as "AT1" and "AT1_P1", which can be changed (ADR-41); take a room out of use when nobody lives in it: its meters are deleted, its invoices, charges and leases are kept (ADR-37) | "Add room 5 to Riverside 1", "Room 5 was pulled down today" | use case |
| HOUSE-02 | Sign a lease, copied from the paper (every field, plus the PDF): kept by the owner and every tenant on it (each needs a phone, may not live there). Signing it sets the room's rent and deposit to the lease's, for the area's types coded RENT and DEPOSIT, which keep their codes and cannot be removed; only a new lease changes them (ADR-36, ADR-41). Either side can end it, with a reason. A renewal is a new lease | "Room 2: new lease for Anh B from 1/12, 3 million, deposit 3 million" | use case |
| HOUSE-03 | Move residents in and out; a person lives in one room at a time, in any area. One person is added to or taken out of a room only while it has a lease in force; a tenant on the lease cannot leave while others stay, and the last one leaves only once every issued invoice is paid, nothing waits on the tab and no voided month is left to make again (ADR-53, ADR-55). Taking tenants in with a lease is one workflow call on the move-in day: new tenants and their papers, the lease, the day's readings, the deposit and other amounts, the moves and the move-in draft (ADR-44) | "B and C move into AT1_P2 today", "C moves into room 2" | use case |
| HOUSE-04 | Keep each person's papers as documents with every field and the scans: ID card, residence registration, contact details (one phone, email, Zalo or other contact each, checked for its kind; a person keeps several, ADR-28). The LLM reads a paper from its photo or file, or the details from a message, and the owner confirms the fields (ADR-22, ADR-57). The bot stores the files, encrypted, on the server with their backup and cloud copies, and the service records each file and every copy (ADR-49) | (sends a photo of the ID card) | use case (reading the photo, storing files: next) |
| HOUSE-05 | Keep each area's charge types, one list for every kind of money: metered (electricity), per person (water by head, trash), per room (rent, internet; each room can have its own price), or manual (deposit, papers, penalty; added when needed). A new area starts with RENT, DEPOSIT, PAPERWORK and LATE; each type has a code and a name that can be changed, except the codes RENT and DEPOSIT; a new price applies from the next invoice (ADR-27, ADR-41). A per-person or per-room type other than the rent can be for some kinds of room only (ADR-60) | "Riverside 1: water 100k per person" | use case |
| HOUSE-06 | Keep each room's meters: one in use per metered charge type (electricity, water), never shared between rooms; replace a broken meter (ADR-31). A meter can be behind another room's, such as an annex fed from the house: the house's bill takes the annex's usage off (ADR-61) | "Room 3's meter was replaced today: old 1,040, new 0" | use case |
| HOUSE-07 | Record meter readings by text or photo; the bot reads them back for confirmation | "P1 1315, P2 1042" | use case; in chat, saved at once and shown as drafts (ADR-63); reading the photo: next |
| HOUSE-08 | Give a room a discount: a negative charge of the type it lowers, on the tab like any credit; a discount that repeats is added by the app before each invoice (ADR-33) | "Room 1 pays half the internet" | use case |
| HOUSE-09 | Put an amount on a room's tab: a deposit, the papers at move-in, a penalty, a repair, damages, a credit (amount + note); cancel it with a reason while it is not issued | "Room 3 paid 3 days late, fine 300k" | use case |
| HOUSE-10 | Make invoices as drafts, one per room and period (a move-in invoice when a tenant moves in), review them (Excel file + list in chat), then issue them (ADR-36); a whole area at once: the readings and amounts of the rooms given in one call, the other let rooms reported as drafted, issued or waiting for data; then every draft issued in one call (ADR-42); the bot saves each issued invoice as a PNG with no personal data, then sends its filename and path to Housing to record against the invoice (ADR-49, ADR-52) | "Make December's invoices", "B moved into room 2 today" | use case; in chat: drafts shown, issued at one button (ADR-63); each issued invoice drawn, recorded and sent as a picture (ADR-52) |
| HOUSE-11 | Void a wrong invoice (with a reason): its items are cancelled; the bot asks which owner's items to add again, then makes a new one | "Void room 2's December invoice: wrong reading" | use case |
| HOUSE-12 | Record payments, also partial ones, and money paid back to a tenant; write a note on any invoice at any time (ADR-30) | "Room 3 paid 2 million", "Sent room 3 its deposit by transfer" | use case; in chat: read back, recorded at one button, oldest first, the rest on the tab as the type the owner names (ADR-64) |
| HOUSE-13 | Move out only on the last day of a period, rent paid is not given back: a final invoice for the last usage and the tab, with the whole deposit written on the lease given back as a negative deposit charge, and what the owner keeps for damage as a charge of its own (ADR-55); a negative invoice is settled by paying the tenant back (ADR-30). Two workflow calls: prepare the final draft, then move out, which issues and settles it, moves everyone out and ends the lease, once every earlier invoice is paid (ADR-44) | "Room 3 moves out on the 4th" | use case |
| HOUSE-14 | Ask questions: the areas, an area's rooms and prices, a room (residents, lease, meters, tab, invoices), an invoice or a draft, who owes what (or only who is late), which leases, registrations or ID cards run out soon, the tenants and where they live (ADR-45) | "Who hasn't paid this month?", "What runs out in the next 30 days?" | use case; in chat: who owes what, or only who is late (ADR-64) |
| HOUSE-15 | See the whole database in one fixed Excel workbook, edit it there and confirm the changes (ADR-57, ADR-59); it stays in a folder on the owner's machine (ADR-62); one question gives the app everything the service keeps | "Bring the workbook up to date" | use case; `/workbook` reads back every sheet the owner edits |
| HOUSE-16 | Remove whatever was added, when nothing depends on it (ADR-39): an area once its rooms are removed; a charge type other than RENT and DEPOSIT that no meter measures and no waiting charge uses; a room's own price; a meter or the last reading typed wrong while not on an invoice; a draft; a payment recorded by mistake; a document (not a lease in force, not the last phone the owner or a tenant on a lease in force needs) and its files; a tenant who lives nowhere and has no lease in force; an owner with no area and no tenant | "Delete the 1,900 reading of room 3", "Remove Anh B's old phone" | use case |
| HOUSE-17 | Keep data two years at most: once a month delete what was finished more than two years ago (paid or voided invoices, waived charges, old readings, ended leases, tenants gone, removed rooms and areas, audit lines), never what is still owed; every copy of a deleted file goes at the same time; database backups are kept 30 days (ADR-43) | the app's monthly run | use case |

### Money rules

- The service does not care which currency it is: amounts are kept exact (115 kWh × 3,500 = 402,500; a part month keeps its fraction), and the app rounds them when it shows or prints them, in the owner's currency (ADR-19).
- A billing period runs from the area's collection day to the day before it next month (5/12 to 4/1). Each invoice is for one room and one period: per-room and per-person charges (rent, internet, water by head) for the period ahead, meter usage up to the reading that closes the month; what the meter shows later is the next month's, also when the invoice is voided and made again (ADR-26, ADR-54). A room has one draft at a time: it is issued or removed before the next reading, another draft, a void or removing the room. A voided month is made again before a later month's invoice. The invoice is due a set number of days after it is issued.
- Every amount belongs to one of the area's charge types (ADR-27). The rent is the room's own price for the rent type, not the lease's; a new price applies to invoices made after it.
- Moving in mid-period: the move-in invoice has every per-room and per-person charge from the move-in day to the end of the period (20/11 to 4/12 is 15 of 30 days), plus the deposit and the papers from the tab. It has no usage: the meter reading on the move-in day is where the tenant's usage starts, and usage while a room is empty is the owner's, also on a meter replaced then.
- Per-room and per-person charges are whole periods, except on a move-in invoice (ADR-17, ADR-26). Moving out is only at the end of a period, so nothing is refunded; the final invoice is the same period made again, with only the new usage and the tab.
- An invoice cannot be made while one of the room's meters has no new reading, or no reading on the move-in day (ADR-13).
- A meter that also counts another room's is billed less that room's usage over the same days: 623 − 200 = 423 kWh. Both meters are read on the same day (ADR-61).
- An item added to a room's tab goes on the room's next invoice (ADR-26). Every item has a status: on the tab, on a draft, issued or cancelled (ADR-21).
- An issued invoice never changes. A wrong one is voided with a reason, unless it has payments; voiding cancels its items and puts nothing back by itself (ADR-21).
- The LLM never does arithmetic; code does.

### Who does what

The housing service only does what it is told, like a brush that does not paint by itself (ADR-18). It offers two tiers (ADR-42): workflows that do a whole job the owner asks for, such as billing an area, and the small tasks they are made of, for corrections. Watching, reminding and choosing belong to the app and its LLM:

| The service | The app and its LLM |
| --- | --- |
| Keeps the data and refuses anything that breaks a rule (ADR-15) | Talks to the owner, reads photos, asks before acting |
| Works out invoices, records payments either way | Chooses which invoice a payment goes to (oldest first) |
| Bills a whole area in one call: readings, amounts, a draft per let room; checks every step first and saves nothing if one breaks a rule (ADR-42) | Sends the area's readings and amounts in one call, shows the problems or the drafts to the owner |
| | Asks the owner about an overpayment, then adds a credit to the tab |
| | Adds a room's repeating discount to the tab before each invoice it makes (ADR-33) |
| | After a void, asks which owner's items to add again |
| Takes tenants in and sees them out in the order that keeps the money right, one workflow each (ADR-44) | Reads the papers and the meters, shows the drafts, calls the workflows; renews a lease (end it, sign a new one) and changes who lives in a room with small tasks |
| | Answers "who owes what", "what expires soon"; sends the Excel file |
| Stores invoice data, the filename and path of each saved invoice PNG (ADR-52), and the records of scanned documents and their copies, never a file itself (ADR-49) | Stores encrypted scans. Renders each issued invoice as a PNG, saves it in a folder and then registers its filename and path with Housing |
| Knows each owner by the id it made for them | Keeps which Telegram account is which owner in each service, and sends that id in the `owner-id` header of every call (ADR-46) |

### MVP is done when

The owner, on Telegram, can: set up an area with its rooms, charge types and meters; sign leases and move residents in; send the month's meter readings (typed or a photo) and confirm them; receive the draft invoices as an Excel file and a list, add penalties, and issue them; record payments; and move a tenant out with a final invoice and the deposit settled. Every amount matches the money rules above.

## After the MVP

The specialists from the first design stay planned and get their own ADRs before any work starts:

- **Secretary:** routes each request to the right specialist; answers plain chat.
- **Life:** reminders, to-dos, calendar, study deadlines, mail and the file store.
- **Finance:** expenses and budgets; work shifts, pay and a tax estimate.
- **Market (Python):** deep analysis of a company or sector with cited evidence; forecasts logged and scored.
- **Learning:** lectures, PTE practice, papers explained, a morning science digest, job applications.

## Out of scope

- Sending anything to tenants: the owner sends invoices and messages themselves.
- Moving money, trading, or anything that needs the owner's bank login.
- Replying to anyone but the owner.
- Legal or tax advice: the bot gives references; the owner decides.

## Non-functional requirements

| Item | Requirement |
| --- | --- |
| Accuracy | Every invoice is issued only after the owner confirms the draft; amounts follow the money rules exactly |
| Security | See [security.md](security.md): secrets never in the repository; personal details and papers encrypted, and sent to an LLM only once, to read what the owner sends and confirm its fields (ADR-22, ADR-57) |
| Availability | Runs on the home server with Docker Compose (ADR-07) |
| Observability | Every change is recorded in an audit log table (ADR-12): one line per small task, one per room a workflow changed (ADR-42); lines are kept two years (ADR-43) |
| Cost | API cost kept low: the bot tells the owner at 80% of a monthly limit and stops asking the LLM at the limit (ADR-58) |
