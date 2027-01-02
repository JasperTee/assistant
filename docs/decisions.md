# Decisions (ADRs)

One entry per architecture decision, newest last. The owner makes each decision; this file records it.

For the current Assistant, start with [ADR-90](#adr-90--single-user-assistant-domain)
for identity, memory and recurrence, [ADR-91](#adr-91--retire-the-standalone-telegram-app)
for the retired bot, [ADR-92](#adr-92--task-results-and-agent-turns) for execution
and [ADR-93](#adr-93--assistant-storage-and-external-adapters) for Infrastructure,
with its tools changed by [ADR-94](#adr-94--the-official-mcp-sdk-without-shared-contracts).
The [Presentation handoff](domain-map.md#9-presentation-handoff) lists open design questions.

| ADR | Decision | Date |
| --- | --- | --- |
| [01](#adr-01--c-net-with-python-for-market) | C# .NET, with Python for market (version: ADR-95) | 2026-11-29 |
| [02](#adr-02--microservices-over-grpc) | Microservices over gRPC | 2026-11-29 |
| [03](#adr-03--a-secretary-bot-and-specialist-bots) | A Secretary bot and specialist bots | 2026-11-29 |
| [04](#adr-04--postgresql) | PostgreSQL | 2026-11-29 |
| [05](#adr-05--clean-architecture-inside-each-c-service) | Clean Architecture inside each C# service | 2026-11-29 |
| [06](#adr-06--several-llm-providers-behind-one-interface) | Several LLM providers behind one interface | 2026-11-29 |
| [07](#adr-07--docker-compose) | Docker Compose | 2026-11-29 |
| [08](#adr-08--mvp-electricity-bills-in-housing) | MVP: electricity bills in Housing | 2026-11-29 |
| [09](#adr-09--electricity-billing-rules) | Electricity billing rules (partly superseded by ADR-11) | 2026-11-29 |
| [10](#adr-10--housing-domain-model) | Housing domain model (superseded by ADR-11) | 2026-11-29 |
| [11](#adr-11--monthly-invoices-rent-and-flexible-bills) | Monthly invoices: rent and flexible bills (ID card rule: changed by ADR-22 and ADR-57) | 2026-11-29 |
| [12](#adr-12--areas-rooms-leases-and-residents) | Areas, rooms, leases and residents (partly superseded by ADR-20) | 2026-11-29 |
| [13](#adr-13--charges-meters-and-invoices) | Charges, meters and invoices | 2026-11-29 |
| [14](#adr-14--plain-guid-ids-and-exact-amounts) | Plain Guid ids and exact amounts | 2026-11-29 |
| [15](#adr-15--one-exception-system-per-service) | One exception system per service | 2026-11-29 |
| [16](#adr-16--rent-always-at-the-start-of-the-month) | Rent always at the start of the month (superseded by ADR-26) | 2026-11-29 |
| [17](#adr-17--monthly-charges-are-whole-months) | Monthly charges are whole months | 2026-11-29 |
| [18](#adr-18--the-room-tab-payments-and-the-deposit) | The room tab, payments and the deposit (voiding: superseded by ADR-21) | 2026-11-29 |
| [19](#adr-19--currency-neutral-services) | Currency-neutral services | 2026-11-29 |
| [20](#adr-20--documents-kept-by-people) | Documents kept by people; a lease is a document (billing from the lease: superseded by ADR-26) | 2026-11-30 |
| [21](#adr-21--a-status-on-every-charge-item) | A status on every charge item | 2026-11-30 |
| [22](#adr-22--the-llm-reads-the-id-card) | The LLM reads the ID card, and the residence registration the same way (every paper: ADR-57) | 2026-11-30 |
| [23](#adr-23--the-housing-database) | The housing database | 2026-11-30 |
| [24](#adr-24--use-cases-and-their-ports) | Use cases and their ports | 2026-11-30 |
| [25](#adr-25--the-database-protects-its-data) | The database protects its data | 2026-11-30 |
| [26](#adr-26--billing-periods) | Billing periods | 2026-11-30 |
| [27](#adr-27--charge-types-one-list-for-every-kind-of-money) | Charge types: one list for every kind of money | 2026-11-30 |
| [28](#adr-28--one-contact-per-contact-detail) | One contact per contact detail | 2026-11-30 |
| [29](#adr-29--domain-folders-and-explicit-types) | Domain folders and explicit types | 2026-11-30 |
| [30](#adr-30--the-deposit-is-a-charge-payments-go-both-ways) | The deposit is a charge; payments go both ways | 2026-12-01 |
| [31](#adr-31--meters-belong-to-rooms) | Meters belong to rooms | 2026-12-01 |
| [32](#adr-32--rooms-do-not-hold-their-leases) | Rooms do not hold their leases | 2026-12-01 |
| [33](#adr-33--a-discount-is-a-charge-not-an-exemption) | A discount is a charge, not an exemption | 2026-12-02 |
| [34](#adr-34--names-in-two-parts) | Names in two parts | 2026-12-02 |
| [35](#adr-35--a-lease-names-its-owner-and-tenant-and-points-to-its-room) | A lease names its owner and tenant and points to its room | 2026-12-02 |
| [36](#adr-36--a-lease-sets-the-rooms-rent-and-deposit) | A lease sets the room's rent and deposit | 2026-12-02 |
| [37](#adr-37--removing-a-room) | Removing a room | 2026-12-02 |
| [38](#adr-38--signing-names-the-rent-and-deposit-types) | Signing names the rent and deposit types | 2026-12-03 |
| [39](#adr-39--whatever-is-added-can-be-removed) | Whatever is added can be removed | 2026-12-03 |
| [40](#adr-40--rent-and-deposit-are-found-by-name) | Rent and deposit are found by name | 2026-12-03 |
| [41](#adr-41--codes-for-areas-rooms-and-charge-types) | Codes for areas, rooms and charge types | 2026-12-03 |
| [42](#adr-42--two-tiers-of-use-cases-workflows-and-small-tasks) | Two tiers of use cases: workflows and small tasks | 2026-12-03 |
| [43](#adr-43--data-is-kept-two-years-at-most) | Data is kept two years at most | 2026-12-03 |
| [44](#adr-44--taking-tenants-in-and-seeing-them-out) | Taking tenants in and seeing them out | 2026-12-03 |
| [45](#adr-45--the-apps-questions-and-the-grpc-entry) | The app's questions and the gRPC entry | 2026-12-03 |
| [46](#adr-46--the-grpc-api) | The gRPC API | 2026-12-03 |
| [47](#adr-47--load-once-filter-in-the-database) | Load once, filter in the database | 2026-12-03 |
| [48](#adr-48--docker-on-the-home-server) | Docker on the home server | 2026-12-03 |
| [49](#adr-49--the-bot-keeps-the-files-the-service-keeps-the-data) | The bot keeps the files, the service keeps the data (invoice images: changed by ADR-52) | 2026-12-09 |
| [50](#adr-50--one-call-at-a-time-for-each-owner) | One call at a time for each owner | 2026-12-09 |
| [51](#adr-51--changing-the-field-key) | Changing the field key | 2026-12-09 |
| [52](#adr-52--housing-records-the-issued-invoice-image-location) | Housing records the issued invoice image location | 2026-12-10 |
| [53](#adr-53--leaving-a-room) | Leaving a room | 2026-12-10 |
| [54](#adr-54--a-month-is-closed-once) | A month is closed once | 2026-12-10 |
| [55](#adr-55--the-final-draft-and-the-move-in-draft) | The final draft and the move-in draft | 2026-12-10 |
| [56](#adr-56--the-telegram-app) | The Telegram app | 2026-12-10 |
| [57](#adr-57--what-goes-through-telegram-and-to-the-llm) | What goes through Telegram and to the LLM | 2026-12-10 |
| [58](#adr-58--the-llm-in-the-telegram-app) | The LLM in the retired Telegram app (historical) | 2026-12-11 |
| [59](#adr-59--the-workbook-shows-the-whole-database) | The workbook shows the whole database | 2026-12-11 |
| [60](#adr-60--charges-by-kind-of-room) | Charges by kind of room | 2026-12-11 |
| [61](#adr-61--a-meter-behind-another) | A meter behind another | 2026-12-11 |
| [62](#adr-62--the-workbook-stays-in-a-folder) | The workbook stays in a folder | 2026-12-11 |
| [63](#adr-63--bills-in-chat) | Bills in chat | 2026-12-13 |
| [78](#adr-78--a-new-assistant-around-the-existing-housing-service) | A new assistant around the existing Housing service | 2026-12-17 |
| [79](#adr-79--shared-assistant-execution-rules) | Shared assistant execution rules (superseded by ADR-90 and ADR-92) | 2026-12-18 |
| [80](#adr-80--assistant-context-and-tool-discovery) | Assistant context and tool discovery (superseded by ADR-90, ADR-92 and ADR-93) | 2026-12-18 |
| [81](#adr-81--mcp-and-generated-business-contracts) | MCP and generated business contracts (contracts: superseded by ADR-94) | 2026-12-18 |
| [90](#adr-90--single-user-assistant-domain) | Single-user assistant domain (partly superseded by ADR-91 and ADR-92) | 2026-12-25 |
| [91](#adr-91--retire-the-standalone-telegram-app) | Retire the standalone Telegram app | 2026-12-26 |
| [92](#adr-92--task-results-and-agent-turns) | Task results and agent turns | 2026-12-26 |
| [93](#adr-93--assistant-storage-and-external-adapters) | Assistant storage and external adapters (tools: partly superseded by ADR-94) | 2026-12-28 |
| [94](#adr-94--the-official-mcp-sdk-without-shared-contracts) | The official MCP SDK without shared contracts | 2027-01-02 |
| [95](#adr-95--net-11) | .NET 11 | 2027-01-02 |

## ADR-01 — C# .NET, with Python for market

- **Context:** the project is a learning and CV piece for a .NET career; market analysis leans on Python's data libraries.
- **Options:** (a) C# everywhere; (b) C# with Python for `market`; (c) Python everywhere.
- **Chosen:** (b). Every service is C# .NET 10 except `market`, which is Python.

## ADR-02 — Microservices over gRPC

- **Context:** each business area (life, housing, finance, learning, market) has its own data and rules.
- **Options:** (a) one modular app; (b) one service per area, called over gRPC.
- **Chosen:** (b). Each area is its own service with its own database. The bot app calls services over gRPC; services never call the bot app.
- **Cost:** more to run and deploy than one app, accepted as practice for real-world systems.

## ADR-03 — A Secretary bot and specialist bots

- **Context:** one bot holding every area's tools would send a long tool list on every request.
- **Options:** (a) one bot with every tool; (b) a Secretary that routes to specialist bots.
- **Chosen:** (b). The Secretary only routes; each specialist is its own Telegram bot and holds its area's tools.

## ADR-04 — PostgreSQL

- **Options:** (a) PostgreSQL; (b) SQLite.
- **Chosen:** (a), run in Docker on the home server. Each service has its own database; `pgvector` is available for document search.

## ADR-05 — Clean Architecture inside each C# service

- **Options:** (a) Clean Architecture rings; (b) vertical slices.
- **Chosen:** (a). Each C# service has `Domain` (models, ports; references nothing), `Application` (use cases), `Infrastructure` (database, external APIs) and an entry project (`Api` for a service, `Bot` for the bot app). Project references enforce the direction: a project may reference only the rings inside it.

## ADR-06 — Several LLM providers behind one interface

- **Options:** (a) Claude only, behind an interface; (b) several providers from the start.
- **Chosen:** (b). The Application ring talks to one `ILlmProvider` port; Infrastructure has one adapter per provider (Claude first), and config picks the provider per persona.

## ADR-07 — Docker Compose

- **Options:** (a) Docker Compose; (b) .NET Aspire.
- **Chosen:** (a). One container per service plus PostgreSQL; the same Compose file runs on the laptop and on the home server.

## ADR-08 — MVP: electricity bills in Housing

> Superseded by ADR-11: the MVP is monthly invoices (rent and every fee), not electricity alone.

- **Context:** Secretary, Life, Housing, Finance and Market are all wanted, but building them all before anything works is too much at once.
- **Chosen:** the first working version is **electricity billing in Housing**: work out each room's share of the electricity bill. Only the owner uses it.
- **Then:** the Secretary and the other specialists (Life, Finance, Market), then Learning. The billing rules are decided by the owner before any code (a new ADR).

## ADR-09 — Electricity billing rules

> Partly superseded by ADR-11: price per area, more charge types, rent and invoices. Meters, move-out readings and rounding still hold.

- **Context:** the MVP (ADR-08) works out each room's electricity charge. The owner set the rules below.
- **Chosen:**
  - **Meters:** each room has its own sub-meter. A room's usage is its reading this month minus its reading last month, in kWh.
  - **Price:** one fixed price per kWh, set by the owner in config. It does not depend on the provider's bill.
  - **Shared costs:** the daily supply charge and the shared areas are paid by the owner, not split across rooms.
  - **Period:** monthly; the owner records every room's reading once a month.
  - **Moving out:** the meter is read on the move-out day and the leaving tenant pays up to that reading at once. A new tenant starts from a reading taken on the move-in day.
  - **Empty room:** usage between a move-out reading and the next move-in reading is paid by the owner.
  - **Readings:** the owner types them ("P1 12345, P2 23456") or sends a photo of the meter. The LLM only reads the numbers; the bot repeats them back and the owner confirms before anything is calculated. All arithmetic is done in code, never by the LLM.
  - **Rounding:** each room's charge is rounded to the nearest 1,000, only at the last step. An amount exactly halfway (…500) goes to the even thousand (banker's rounding, `MidpointRounding.ToEven`, the C# default).
  - **Output:** a table for the owner: room, previous and current reading, kWh, charge.
- **Checks:** a reading lower than last month's (meter replaced or a typo) stops the calculation and the bot asks the owner; it never guesses.
- **Example** (fake numbers, price 3,500 per kWh):

  | Room | Last month | This month | kWh | Charge |
  | --- | --- | --- | --- | --- |
  | P1 | 1,200 | 1,315 | 115 | 402,000 (402,500 halfway, to even) |
  | P2 | 980 | 1,042 | 62 | 217,000 |

## ADR-10 — Housing domain model

> Superseded by ADR-11: areas instead of one house, residents and residence registration, flexible charges.

- **Context:** the owner wants an object-oriented model, from the biggest object down, with behaviour inside the objects that own the data.
- **Chosen:** a rich domain model in `Housing.Domain`:

  ```text
  House                      root: every change goes through it
   ├─ Owner : Person
   └─ Rooms: Room
        ├─ Leases: Lease     the rental contract: tenant, start, end, monthly rent, deposit, contract PDF
        │    └─ Tenant : Person
        └─ MeterReadings     whole numbers; Monthly, MoveIn or MoveOut

  abstract Person ── Owner
                  └─ Tenant
  ```

  - `House`: `AddRoom`, `MoveIn`, `MoveOut`, `RecordMonthlyReading`, `CalculateMonthlyElectricity`.
  - `Room` keeps its leases and readings private; outside code reads them but changes them only through methods.
  - `Person`, not `User`: tenants do not sign in, so they are people, not accounts.
- **Input errors:** a reading lower than the previous one, or dated before it, is an input error. The bot checks it first and asks again. `Room` also refuses it with an exception, as the last guard of its invariants; in normal use that exception never fires.
- **Contract PDF:** stored in PostgreSQL in its own table; a `Lease` keeps only a reference to it, so loading a house does not load every PDF. A contract holds personal data, so it is never sent to an LLM or to Telegram (see `docs/security.md`).

## ADR-11 — Monthly invoices: rent and flexible bills

> The ID card rule is changed by ADR-22: the LLM reads the photo of an ID card. Other papers and personal details: ADR-57.

> Exemptions are gone: a discount is a negative charge on the tab (ADR-33).

> Areas and rooms are found by a short code (unique among those in use), not by a unique name; ids are never sent to the app (ADR-41).

- **Context:** the owner rents rooms in several areas, and each area charges different fees in different ways. Later the product will serve other landlords too.
- **Scope:** the MVP becomes a monthly invoice per lease: rent plus bills. Only the owner uses it, but every record belongs to one owner, so other landlords can be added later; each landlord sees only their own data.
- **Places:** `Owner → Area → Room`. An area has a name and an address (address stored, not printed) and one owner. Areas and rooms have a Guid v7 id that is never shown, and a name unique within their parent; the bot finds them by name.
- **People:**
  - Every rented room has one named leaseholder (phone required), who may not live there. Residents are recorded too (phone optional). A person may hold several leases but lives in only one room.
  - Every resident must register for temporary residence: registration date, expiry date and document photos are stored. There are no automatic reminders; the owner tracks dates in Excel (see the export in ADR-12).
  - ID-card (CCCD) numbers and photos and registration documents are stored encrypted, visible only to that area's owner, and never sent to an LLM or to Telegram.
- **Charges (bills):** each area has its own list of charge items (electricity, water, internet, trash, …), and each item has its own method:
  - metered: (new reading − old reading) × price. A meter serves one room or is shared by several, and each shared meter chooses how its usage is split: equally or by residents. One unit price per item; no tiered prices;
  - per person: number of residents on the invoice date × price;
  - fixed per room.
  - One price per item for the whole area. A room can be exempted from an item fully or by a percentage. A price change applies from the next invoice; an issued invoice keeps the prices it used.
  - Anything else (a late penalty, a repair, parking) is a one-off extra line the owner asks for in chat ("P1 late 3 days, 100k a day"); code multiplies quantity × price, never the LLM.
- **Rent:** each area sets the collection day; rent is always collected at the start of the month (ADR-16). Moving in or out mid-month is charged by the days lived there. When rent is in advance, the invoice carries the previous month's metered charges.
- **Invoices:** stored when issued and never changed or reprinted. A wrong invoice is voided (kept, marked void) and a new one issued. Payments are tracked per invoice; partial payments are allowed and leave a balance owed.
- **Due date:** the collection day plus N days, set per area. A late penalty is an extra line the owner adds; there is no penalty formula.
- **Moving out:** the deposit covers the final metered charges, unpaid rent and bills, and damages entered by the owner; the bot reports the refund, or what is still owed.
- **Leases:** have a contract end date. A renewal is a new lease.
- **Rounding:** none; see ADR-14.

## ADR-12 — Areas, rooms, leases and residents

> Partly superseded by ADR-20: a lease is a document kept by the owner and its tenants, the residence registration is a document, a phone number lives in a contact detail, and a tenant knows the room they live in.

- **Context:** part 1 of the build order in ADR-11. The owner chose the simplest model that their rules need.
- **Chosen:**

  ```text
  abstract Person ── Owner   (phone required)
                  └─ Tenant  (phone optional; leaseholders need one) ── ResidenceRegistration?

  Area: owner, name, address
   └─ Room: name (unique in the area)
       ├─ Leases: holder, start, contract end, ended on, monthly rent, deposit, contract PDF
       └─ Residents: the tenants living there now
  ```

  - `Room.Residents` holds only the people living there now. Moving out removes them; no rule needs past residents, because issued invoices are stored and never recalculated.
  - History lives in an **audit log table** in the database (who changed what, when), backed up with the data. Log files are for debugging only.
  - A tenant's residence registration (registered on, expires on, document photos) is a small record on `Tenant`; a new registration replaces the old one.
  - A person may hold several leases but lives in only one room. A room has at most one active lease. A renewal ends the old lease and signs a new one.
  - Ids are Guid v7 (time-ordered, so PostgreSQL indexes stay fast); they are never shown. The bot finds areas and rooms by name.
  - Rules that span several areas (one room per resident, unique area names per owner) are checked in the Application ring, which can query every area; the domain checks what one area can see.
  - The CCCD number is not a field on `Tenant`: it is stored encrypted elsewhere and `Tenant` keeps only a reference.
- **Later:** export the whole database to Excel, one sheet per table.

## ADR-13 — Charges, meters and invoices

> Meters are not shared and belong to one room (ADR-31).

> Partly superseded: plain Guid ids and exact amounts (ADR-14, ADR-19), rent always in advance (ADR-16), fees always whole months (ADR-17), periods and no move-out refunds (ADR-26), `Fee`, `ChargeItem` and the room tab instead of charge items and extras (ADR-18).

- **Context:** part 2 of the build order in ADR-11. The owner asked for objects with a few natural verbs, no separate workflow classes, and every change recorded in the audit log.
- **Chosen:**

  | Object | Verbs |
  | --- | --- |
  | `Area` | `AddRoom`, `AddChargeItem`, `AddMeter`, `ReplaceMeter` |
  | `Room` | `SignLease`, `EndLease`, `MoveIn`, `MoveOut`, `AttachMeter`, `Exempt`, `AddExtraCharge`, `CreateInvoice` |
  | `Meter` | `Record`, `Retire` |
  | `ChargeItem` | `ChangePrice`, `Cost` |
  | `Invoice` | `Issue`, `Void` |
  | `Tenant` | `Register` |

  - **Ids:** Guid v7 (ADR-14).
  - **Area settings:** collection day (1–28), due days, and the first-invoice rule (invoice at move-in, or on the next period); a lease can override the first-invoice rule.
  - **Charge items:** metered (one unit price, a unit such as kWh), per person or per room; per-person and per-room items choose to prorate by days or charge the whole month. No tiered prices.
  - **Meters:** a meter is its own object with its readings. Rooms point to it; a shared meter splits usage equally or by residents. Replacing a meter retires the old one with its final reading, creates a new one and points every room to it; usage across a replacement is the sum of both meters on one line.
  - **Draft is a status:** `CreateInvoice` makes a draft (a new draft for the same lease and month replaces the old one). The bot sends the drafts as an Excel file and a list in chat; `Issue` runs only after the owner confirms. Issued invoices never change; `Void` needs a reason, and a new draft replaces a voided invoice.
  - **What an invoice holds:** rent and monthly charges for every month up to the rent month that is not fully billed (so a part month on the next-period rule rolls in); metered usage from the last issued reading, or the move-in reading (usage while empty is the owner's), to the latest reading; extras not yet on an issued invoice. Amounts are exact (ADR-14).
  - **Missing readings:** for a let room, a meter with no reading since the last invoice stops `CreateInvoice` with an `InvoiceException` (`MissingReading`, 325) listing the meters, so the bot can ask for them. The first in-advance invoice at move-in needs none.
  - **Move-out in a month paid in advance:** the final invoice refunds the days not lived for rent and prorated charges, at the price on the issued line; whole-month charges are not refunded.
- **Later (outer rings):** the invoice number (`2026-11-001`) is counted in the database; the Excel file and the chat list are made by the bot.

## ADR-14 — Plain Guid ids and exact amounts

> Rounding to a whole unit is superseded by ADR-19: services never round.

- **Context:** after part 2 the owner reviewed two helpers and dropped both.
- **Chosen:**
  - **Ids:** plain `Guid` (v7, time-ordered), not a typed `Id<T>`. Ids travel between services, not between hand-written calls, so a mixed-up id is unlikely. Replaces the typed ids of ADR-13.
  - **Amounts:** charged exactly as they come out (115 kWh × 3,500 = 402,500). Rounding to 1,000 (ADR-09) is dropped. Only a division (part months, shared meters, exemptions) is rounded to a whole unit, because the owner's currency has no smaller one.

## ADR-15 — One exception system per service

- **Context:** the domain is the last check of every business rule, and the bot must tell the owner what went wrong.
- **Chosen:** every service defines its own exceptions in its domain, in one `Exceptions/` folder, with no library shared between services (ADR-02):

  ```text
  <Service>Exception (abstract)  + Error: <Service>Error(Code, Explanation)
   └─ a few sealed exceptions, one per kind of rule; each lists its rules as static fields in its own code range
  ```

  - Housing has three kinds, grouped by what the owner is doing:

    | Exception | Codes | Covers |
    | --- | --- | --- |
    | `RoomException` | 1xx (10x rooms, 11x leases) | rooms, residents, leases |
    | `PersonException` | 2xx | owners, tenants, residence registration |
    | `InvoiceException` | 3xx (30x invoices, 31x charge items, 32x meters) | everything that makes an invoice; lists the meters involved, such as those missing a reading |

  - Each rule is a `HousingError(Code, Explanation)` field inside its exception class, such as `RoomException.RoomAlreadyLet = new(102, "A room can have only one lease in force at a time.")`: the number and the rule in plain English sit together, with no separate enum. Codes are numbered in ranges like HTTP status codes, so the hundreds digit tells the kind; each exception refuses a rule outside its range, and a test checks every rule has an explanation and a unique code.
  - No more classes: within a kind, the rule's code tells them apart. A new class is added only when a caller must handle an error differently.
  - Mistakes in the calling code (null, empty name, negative price) stay .NET `ArgumentException`s: they are bugs, not broken rules.
  - The message is optional: it is passed only when it adds facts the caller may not know (the last reading, the other room, a date, how many meters); otherwise the message is the rule's explanation. Both are plain English; the bot's LLM explains them to the owner in Vietnamese.

## ADR-16 — Rent always at the start of the month

> Superseded by ADR-26: a period runs from collection day to collection day, and the first part-period is billed by a move-in invoice.

- **Context:** ADR-11 let each area choose rent in advance or in arrears. The owner always collects at the start of the month.
- **Chosen:** no setting. An invoice is for the month it is issued in: rent and monthly charges for that month, and meter usage for the month before (from the last issued reading to the latest one). The first invoice at move-in needs no reading. Replaces the in-advance/in-arrears choice of ADR-11 and ADR-13.

## ADR-17 — Monthly charges are whole months

> Still holds for whole periods (ADR-26); a move-in invoice has no monthly fees.

- **Context:** ADR-13 let each per-person or per-room charge choose to follow the days lived in a part month. The owner found the option confusing.
- **Chosen:** per-person and per-room charges always cost the whole month, even when a tenant moves in or out mid-month, and they are not refunded on a move-out. Only rent follows the days lived (ADR-11). Replaces the prorate option of ADR-13.

## ADR-18 — The room tab, payments and the deposit

> "One action per call, no batch" is replaced by two tiers: workflows that do a whole job for the LLM, such as billing an area, and the small tasks they are made of (ADR-42).

> The deposit is a charge like any other and is given back as a negative charge; payments go either way, and `FromDeposit` and `ReturnDeposit` are gone (ADR-30).

> `Fee` and `ChargeItem` are now `ChargeType` and `Charge` (ADR-27).

> Voiding is superseded by ADR-21: a voided invoice's items are cancelled and nothing goes back on the tab by itself.

- **Context:** part 3 of ADR-11. The owner thinks of an invoice as a list of charge items, adds a penalty as an amount with a note ("+300k, 3 days late"), and wants the service to do only what it is told: "a brush does not paint by itself". Watching, reminding, choosing and multi-step flows belong to the app and its LLM.
- **Chosen:**
  - **Names:** an area's price list is `Fee` (electricity 3,500 per kWh, water 100k per person, internet 100k per room). An amount on a tab or an invoice is a `ChargeItem`: name, amount, optional note, and the period (month) it is billed in. There is no separate kind: an item with a `FeeId` is a fee (its method comes from the `Fee`), an item with only `CoversMonth` is rent, and an item with neither was added by the owner. `ExtraCharge` is removed.
  - **Room tab:** `Room.AddCharge(name, amount, addedOn, note)` puts an owner's item (a penalty, a repair, damages, a credit) on the room's tab. It is billed in the month after it was added, or on the final invoice when the lease has ended. No quantity × price: the owner gives the amount.
  - **Invoices:** `CreateInvoice` adds rent, fees and metered usage, plus the tab's items for that month. `Issue` takes those items off the tab; `Void` puts the owner's items back, and is refused when the invoice has payments.
  - **Payments:** `Invoice.Pay(amount, paidOn, fromDeposit)` records money against one issued invoice, never more than its balance. The invoice keeps its payments, paid amount and balance; `Room.Owed` adds up the balances.
  - **Left to the app:** paying the oldest invoice first; asking the owner about an overpayment and then adding a negative "Overpayment" item; using the deposit to pay what is still owed (`Pay` with `fromDeposit`); working out the refund.
  - **Deposit:** `Lease.ReturnDeposit(amount, returnedOn)` records what was given back, once, after the lease has ended. What the tenant still owes is the balance of their invoices.

## ADR-19 — Currency-neutral services

- **Context:** the housing service had the currency in its names and rounded divisions to a whole unit. The owner: the currency does not matter, it is only a service.
- **Chosen:** services do not know the currency. Money properties have no currency suffix (`Amount`, `MonthlyRent`, `UnitPrice`, `Deposit`, `Balance`), and services never round: a part month or a shared meter keeps its exact `decimal`. The app rounds when it shows or prints an amount, in the owner's currency. Replaces the rounding rule of ADR-14.

## ADR-20 — Documents kept by people

> Partly superseded by ADR-26: invoices no longer read the rent or the dates from the lease; the lease has no real move-in day and no first-invoice setting. The deposit given back is a charge, not part of the lease (ADR-30).

> Files: the Housing bot stores them, encrypted, and makes their copies; the service keeps only each file's record and copies (ADR-49).

- **Context:** the owner wants every paper (ID card, lease, residence registration) as an electronic copy with every field on the paper, not only an id and a photo. Papers describe a person and also link objects together: a lease links the owner, the tenant and the room. A paper belongs to people, and the lease and the contract are the same thing, so they are one class.
- **Chosen:**

  ```text
  abstract Document: id, files (each file: type, size, SHA-256, locations: server | backup | cloud; no original name, ADR-25)
   ├─ IdentityCard           number, full name, birth date, sex, nationality, place of origin, place of residence, issued on, expires on
   ├─ ResidenceRegistration  full name, ID number, birth date, address, start, expires on, registered by, confirmed on
   ├─ ContactDetail          one kind and one value (ADR-28)
   └─ Lease                  the paper: number, signed on, landlord and renter (name, ID number, phone, address, birth date),
                             premises, start, contract end, monthly rent, deposit, payment day, most occupants, other terms
                             and after signing: room, real move-in day, ended on and why, deposit given back

  abstract Person: id, name, Documents ── Owner (a contact detail with a phone required)
                                       └─ Tenant (RoomId: the room they live in now)
  ```

  - **One field for every paper:** `Person.Documents`. A lease is kept by the owner and by every tenant on it; every other kind by one person only. A person may keep several contact details (two phones, two emails); the owner and every tenant on a lease need at least one with a phone.
  - **The lease holds what invoices need:** the rent, the deposit and the dates are read from the lease in force. The real move-in day (`MovedInOn`, the start day unless given) is where rent starts; `EndedOn` is the real last day. A renewal, also at a new price, is a new lease. `Room` no longer holds a holder.
  - **Methods sit on the thing that changes**, named by the event: `owner.SignLease(room, tenants, lease)` (the lease does not exist before), `lease.End(endedOn, reason)` (either side may end it; the reason is free text), `lease.ReturnDeposit(...)`, `tenant.MoveIn(room)` and `tenant.MoveOut(room)` (only the person changes), `meter.Record(...)`, `invoice.Issue(...)`, `invoice.Pay(...)`.
  - **One room per person, in any area:** `Tenant.RoomId` is checked by `MoveIn`; the bot loads only that tenant and that room.
  - **Files** are stored as links: the service encrypts a file and writes it to a folder on the server; a backup job copies it and records each copy with `AddLocation`. A file keeps at least one copy.
  - **Encryption:** names, phone numbers, emails and every field of an ID card, a residence registration and a lease party are stored encrypted, and so is every file. Money, dates and room names stay readable, because invoices and "expires soon" lists need them.
  - Document rules are `PersonException` 21x: 211 a document expires after it starts, 212 a personal document has one holder, 213 a file keeps a copy.

## ADR-21 — A status on every charge item

> `Fee` and `ChargeItem` are now `ChargeType` and `Charge` (ADR-27).

- **Context:** the owner wants one table of charge items, each with a status and the invoice it is on, and a way to cancel an item. Putting items back on the tab by itself after a void is the kind of choice the service should not make (ADR-18).
- **Chosen:**
  - `ChargeItem.Status`: `OnTab` (waiting, on no invoice), `Draft`, `Issued`, `Cancelled`; `InvoiceId` is the invoice it is on.
  - `room.CancelCharge(itemId, reason)` cancels an owner's item that is on the tab or on a draft; on a draft it leaves the draft and the total drops. An issued item cannot be cancelled alone: void its invoice.
  - `invoice.Void(reason)` cancels every item on the invoice, which keeps showing what was issued. Nothing goes back on the tab: the app asks the owner and adds again what is still owed with `AddCharge`.
  - A new draft for the same lease and month gives the owner's items of the old draft back to the tab, then takes them again.

## ADR-22 — The LLM reads the ID card

> The residence registration is read from its photo the same way, owner confirming each field (2026-12-03). This is the app's flow: the service only stores the fields it is given. Every other paper, the lease included, and details typed in a message: ADR-57.

- **Context:** typing every field of an ID card (CCCD) by hand is slow. The owner decided the LLM reads the card from a photo, which changes the rule that ID card data never reaches an LLM (ADR-11).
- **Chosen:**
  - The owner sends a photo of the ID card to the bot; the LLM reads its fields; the bot reads them back and the owner confirms or corrects them before `IdentityCard` is saved, the same flow as meter readings.
  - The photo and the fields are sent to the LLM only for that one reading; later requests never include them.
  - Everything else stays as before: the card's fields and the photo are stored encrypted and seen only by the owner of that area.

## ADR-23 — The housing database

> The schema now comes from EF Core migrations, which the tests run too (ADR-46).

> `Fee` and `ChargeItem` are now `ChargeType` and `Charge` (ADR-27).
> Areas, rooms and charge types are unique by code, stored in capitals, no longer by a `citext` name (ADR-41).

> `rooms.exemptions` is gone (ADR-33).

- **Context:** the domain is one rich model (an area with its rooms, a room with its leases, tab and invoices). The owner wants each command to load only what it needs ("charging room 11 does not need every room"), and the personal fields encrypted.
- **Chosen:**
  - **Rings (Clean Architecture, ADR-05):** only Infrastructure knows the database: `HousingDbContext` (EF Core, PostgreSQL) lives there. The Application ring references only the domain. It declares its ports, one repository per thing a command starts from and a unit of work that saves, and Infrastructure implements them with LINQ that loads only what the command needs; EF Core links what it loads to the objects already loaded. The ports come with the use cases.
  - **Only what is loaded:** an area holds only the rooms a command loaded, so the room-name check moves from `Area.AddRoom` to the Application ring, backed by a unique index. `CreateInvoice` loads the room, its residents, open items and invoices that are not voided, the area's fees, and the room's meters (ADR-31).
  - **Tables** (protected by ADR-25): `areas`, `rooms`, `fees`, `meters` + `meter_readings`, `people` (owners and tenants, `kind`), `documents` + one table per kind (`identity_cards`, `residence_registrations`, `contact_details`, `leases`) + `person_documents` + `document_files` + `file_locations`, `invoices` + `payments`, `charge_items`.
  - **Charge items:** one table. The owner's items keep their room (`room_id`) whatever their status, and `Room.Tab` shows those on the tab or on a draft. Items on an invoice have `invoice_id`. A replaced draft is deleted with its rent and fee items, and its owner's items go back on the tab.
  - **Formats:** names of areas, rooms and fees are `citext`, so uniqueness ignores case. Enums are stored as text. Ids are made by the domain, never by the database. Meter segments and exemptions are protobuf bytes (`bytea`), smaller and faster than JSON; nobody reads them in SQL.
  - **Encryption:** personal fields are `bytea`, encrypted with AES-256-GCM and a new nonce per value; the key comes from secrets. Encrypted fields cannot be searched in SQL: the app loads the owner's people and compares in memory.
  - **Schema:** tests create it from the model on a real PostgreSQL in Docker (Testcontainers); the first migration comes with the gRPC entry point.

## ADR-24 — Use cases and their ports

> "One action per method" now holds for the small tasks; workflows do a whole job and save once (ADR-42). Commands take codes, not ids (ADR-41).

- **Context:** the owner wants strict Clean Architecture, laid out as a large company would: the use cases must not know EF Core or PostgreSQL.
- **Chosen:**
  - **Application references only the domain.** It holds the use cases and the ports they need:
    - `IAreaRepository`, `IRoomRepository`, `IPersonRepository`, `IDocumentRepository`, `IInvoiceRepository`;
    - `IAuditLog`;
    - `IUnitOfWork`.
  - **Infrastructure implements the ports** with EF Core (`PostgresRoomRepository`…), over one `HousingDbContext` per command. A repository loads one piece, and its `Load…` methods add what a command needs on top, so a command loads only what it uses. Example: `CreateInvoice` loads the room, then `LoadForInvoiceAsync` adds its residents, its tab, the lease's invoices and the rooms sharing its meters.
  - **Services are shaped like the exceptions:** `HousingService` holds what they share and saves a command's changes with one audit line, in one transaction. On top of it:
    - `RoomService`: areas, rooms, leases, residents, tab;
    - `PersonService`: owners, tenants, documents;
    - `InvoiceService`: fees, meters, invoices, payments.
  - **One action per method.** Every method takes the owner's id, and finds only that owner's data. Something missing or belonging to another owner is "not found": 107 area, 108 room, 117 lease, 203 person, 214 document, 215 file, 308 invoice, plus the existing 312 fee and 321 meter. 109 is a duplicate area name, and 118 a room that was never let.
  - **Defaults:**
    - A tenant belongs to the owner who added them (`people.owner_id`; an owner's is their own id).
    - An invoice is numbered when issued, per owner and invoice month (`2026-12-003`); a voided invoice keeps its number.
    - ~~`CreateInvoice` uses the room's newest lease~~: superseded by ADR-26, an invoice is for a room and a period.
    - The audit log has one line per command: owner, command, target, time.
  - **Tests:**
    - `Housing.Application.Tests` checks the use cases with fake ports (NSubstitute).
    - `Housing.Infrastructure.Tests` runs the use cases on PostgreSQL, each command in its own context.

## ADR-25 — The database protects its data

> A removed room's meters and their readings are deleted with it, by EF Core, not by the database (ADR-37).

> Invoices now keep their owner, and a unique index refuses an owner's number twice (ADR-50).

- **Context:** a review of the database found that deleting an area deleted its rooms, invoices and payments with it, and that an area or a tenant could point to an owner who does not exist. The Application ring checks these things first, but the database is the last guard against a new command that forgets a check, or a manual fix in SQL.
- **Chosen:**
  - **No cascade over business data.** An owner, an area, a room, a fee or a lease that other rows depend on cannot be deleted (`RESTRICT` or no action). Only pieces that mean nothing alone go with their parent:
    - a meter's readings;
    - a file's copies;
    - a document's files;
    - the lines of a replaced draft, which EF Core deletes because the command loaded them.
  - **Owner foreign keys:** `areas.owner_id` and `people.owner_id` point to `people`. An owner's own row points to itself.
  - **Lease parties and the deposit return** are complex values in the lease's row (`ComplexProperty`), not owned entities, so the lease table has one foreign key to `documents`, not two.
  - **No original file names:** a document's file keeps no original name, which can name a tenant ("nguyen-van-a-cccd.jpg"). Every stored copy is named after the file's id ("0193ab….jpg"), on the server, in backups and in the cloud; the content type gives the extension.
  - **Invoice numbers stay counted, not constrained:** with one owner and one bot, two invoices are almost never issued at the same moment. A unique number per owner can come later with an `owner_id` on invoices.

## ADR-26 — Billing periods

> Signing a lease now sets the room's rent and deposit (ADR-36); invoices still read them from the room.

> A room has one draft at a time, and an invoice made again after a void keeps its closing reading (ADR-54).

- **Context:** the owner bills the way rooms are let in practice. A tenant pays the deposit, the papers and the rent up to the next collection day when moving in. Bills (electricity, water) are paid at the next collection day, because a new tenant has used nothing yet. A lease is the paper, not the source of the price.
- **Chosen:**
  - **Periods:** a billing period runs from the area's collection day to the day before it next month (5/12 to 4/1). An invoice is for one room and one period (`room.CreateInvoice(year, month, movedInOn?)`). It holds:
    - every per-room and per-person charge for the period ahead (rent, internet, water by head; ADR-27);
    - meter usage from the last issued reading to the latest one;
    - every charge waiting on the tab.
  - **The lease is the paper only:** it has no real move-in day and no first-invoice setting (`FirstInvoice` is gone), and an invoice has no lease. The rent is the room's own price for the "rent" charge type (ADR-27).
  - **Moving in:** the same `CreateInvoice` with the move-in day. It has:
    - every per-room and per-person charge from that day to the end of the period, as a share of the period's days (20/11 to 4/12: 15 of 30 days);
    - for each meter, a line with no usage that marks the reading on the move-in day as where the tenant's usage starts. A reading that day is required.
  - **The owner's charges:** the deposit, the papers, a penalty or a credit go on the tab (`room.AddCharge`), and the tab's charges all go on the room's next invoice. A charge the owner adds keeps the day it was added; a charge the invoice works out keeps the days it covers (`StartOn`, `EndOn`) instead of a month and a number of days.
  - **Moving out:** only at the end of a period, so nothing is refunded. The final invoice is the same period made again: its period charges are already billed, so it has only the new usage and the tab.
  - Rules: 302 is now "a move-in day must be inside the period"; 301 (lease of another room) and 118 (room never let) are gone.

## ADR-27 — Charge types: one list for every kind of money

> The default types are made by the area itself, and a room's rent and deposit come from its lease (ADR-36).

> Exemptions are gone: a discount is a negative charge on the tab (ADR-33).

- **Context:** rent came from the room, electricity and water from the area's fees, and the deposit, the papers and penalties were free text. The owner wants one list of the kinds of money an area takes, so every amount has a kind and "how much did penalties bring in this year" has an exact answer. "Fee" was the wrong word once rent and the deposit are in the list.
- **Chosen:**
  - **Names:** `ChargeType` is one kind of money in an area's list (rent, electricity, deposit, late penalty); `Charge` is one amount for one room, on its tab or on an invoice. They replace `Fee` and `ChargeItem` (tables `charge_types`, `charges`; folder `Charges/`). Every charge belongs to a type and keeps the type's name.
  - **Methods** (`ChargeMethod`):
    - `Metered`: usage × price, such as electricity; needs a price and a unit.
    - `PerPerson`: residents × price per period, such as water by head or trash; needs a price.
    - `PerRoom`: one price per room per period, such as rent or internet. The area's price is optional, and each room can have its own (`room.SetPrice`). With neither, the invoice is refused (317) rather than billing 0.
    - `Manual`: only when the owner adds it to the tab, such as the deposit, the papers or a penalty. The price is an optional default; the owner can give another amount, and must give one when there is no default (318).
  - **Credits:** a negative charge of any type, such as rent −500,000 for an overpayment. There is no separate "discount" type.
  - **A new area** starts with "Rent" (per room, no price), "Deposit", "Paperwork" and "Late payment" (manual, no price); the app shows the names in the owner's language; the owner adds electricity, water and the rest, and sets each room's rent.
  - **Stored:** a room's own prices are stored like its exemptions, one amount per charge type as protobuf bytes (`rooms.prices`).
  - Rules: 311 to 315 now speak of charge types; new 316 (metered and per-person types need a price), 317 (no price for a per-room charge), 318 (no amount and no default), 319 (only per-room types take a room's price).

## ADR-28 — One contact per contact detail

- **Context:** a contact detail held a phone and an email side by side. The owner wants each one to hold a single contact under one general name, so a person with two phones and an email keeps three contact details.
- **Chosen:**
  - `ContactDetail` has a `Kind` and a `Value`, such as [Phone] 0911111111 or [Email] a@example.com; `Change(value)` keeps the kind. The value is stored encrypted, like every personal field.
  - **Kinds and checks** (rule 216 when a value does not fit):

    | Kind | Check | Accepted | Refused |
    | --- | --- | --- | --- |
    | `Phone` | 0 or + first, then digits only | `0911111111`, `+84911111111` | `0911 111 111`, `09abc`, `911111111` |
    | `Zalo` | the phone number it was registered with, same check | `0911111111` | `tenant.a` |
    | `Email` | an @ and a dot after it | `a@example.com` | `a.example.com`, `a@example` |
    | `Other` | not empty | anything | |

  - The owner, and every tenant on a lease, needs a contact detail of kind phone (rules 201 and 111). A new owner is added with their phone; other contacts are added as documents.

## ADR-29 — Domain folders and explicit types

- **Context:** the domain had seven folders side by side (`Areas/`, `People/`, `Documents/`, `Charges/`, `Meters/`, `Invoices/`, `Exceptions/`) with no visible structure, and a lease, a document, sat in `Areas/`. The owner also wants every variable to say its type: `var` is not specific.
- **Chosen:**
  - **Folders by branch, then by kind:** `Rooms/`, `People/` and `Billing/`, the three branches of the services and the exceptions, each with `Entities/`, `ValueObjects/` and `Enums/` and its own exception at its root; `HousingException` and `HousingError` at the root. Documents, leases included, are under `People/`; charge types, meters and invoices under `Billing/`. Every folder is a namespace.
  - **No `var`:** every variable is declared with its type, and `new` repeats it (`Room room = new Room(...)`). The build refuses `var` (IDE0008 as an error).
  - **Abstract parents for locals:** a local variable whose class has an abstract parent (`Person`, `Document`, `HousingException`) is declared as the parent, and cast where a subclass member is needed: `Person owner = ...; ((Owner)owner).SignLease(...)`. Parameters, properties and return types keep the concrete class.

## ADR-30 — The deposit is a charge; payments go both ways

> The move-out workflow checks that the whole deposit of the lease is given back, once (ADR-55).

- **Context:** the deposit was in three places: the amount written on the lease, the deposit charge on the move-in invoice, and `Lease.DepositReturn` with its own rules. Payments could be marked as taken from the deposit. The owner sees the deposit as a charge like any other: written on the lease, billed as a charge, given back as a charge.
- **Chosen:**
  - **The lease keeps what the paper says,** the rent and the deposit, for the owner to read. `Lease.ReturnDeposit` and `DepositReturn` are gone, with rules 114 and 115.
  - **Giving the deposit back** is a negative charge of the deposit type on the final invoice, which the app adds after reading the lease. Nothing checks it against the deposit taken: it is a charge like any other.
  - **Payments go both ways:** `invoice.Pay(amount, paidOn)` takes what the tenant pays (positive) or what the owner pays back when the invoice is negative (negative). A payment follows the sign of the balance and never goes past it (306). `Payment.FromDeposit` is gone.
  - **Invoice notes:** `invoice.WriteNote(note)` sets one note, such as "deposit sent back by bank transfer on 5/1". A note never changes an amount, so it can be written at any time, even after the invoice is issued or voided.
  - **Moving out, in order** (the app's flow): read the meters on the last day, add the deposit back, make, issue and settle the final invoice, then move the tenant out and end the lease. The final invoice comes first: it bills the tenant's last usage and the tab before they leave.
  - **No Vietnamese and no currency in the repository:** names, examples and test data are in English, and amounts carry no currency. The default charge types are "Rent", "Deposit", "Paperwork" and "Late payment"; the app shows them in the owner's language.

## ADR-31 — Meters belong to rooms

> A meter can be behind another room's, whose bill takes its usage off (ADR-61).

- **Context:** a meter belonged to the area and was attached to one room or shared by several, with a split mode (equally or by residents). The split by residents counted the people living there when the invoice was made, which made the order of a move-out matter for money. The owner does not share meters: a room has its own electricity meter and water meter.
- **Chosen:**
  - **A meter belongs to one room:** `room.AddMeter(chargeType, installedOn, startValue)` and `room.ReplaceMeter(meter, replacedOn, oldFinal, newStart)`. `Area.AddMeter`, `Area.ReplaceMeter`, `Room.AttachMeter` and `SplitMode` are gone. In the database, `meters.room_id` replaces `meters.area_id`, and `rooms.meter_ids` is gone.
  - **One meter in use per metered charge type** in a room (rule 326): electricity and water are two meters. A room that really has two electricity meters uses two charge types, such as "Electricity" and "Air conditioner electricity".
  - **Usage** is the new reading minus the reading the last invoice stopped at (or the move-in mark). A `MeterSegment` keeps those two readings on the charge; it has no share any more.
  - Rules 321 ("the meter does not belong to this room") and 322 ("a retired meter takes no more readings") now speak of rooms.

## ADR-32 — Rooms do not hold their leases

- **Context:** a room held the list of its leases only to check two rules when a lease is signed: one lease in force at a time (102), and a new lease not starting before the last one ended (104). Since ADR-26 a lease is the paper and plays no part in billing, so loading a room loaded leases it did not use.
- **Chosen:**
  - **A room has no lease list.** A lease points to its room (`Lease.RoomId`); `owner.SignLease` sets it.
  - **Rules 102 and 104 move to the Application ring:** `RoomService.SignLeaseAsync` asks the database for the room's last lease (the one in force, or else the one that ended last) through `IDocumentRepository.FindLastLeaseAsync`, then checks both rules.
  - **The database is the last guard:** a unique index on `leases.room_id` where `ended_on` is null lets a room have only one lease in force.

## ADR-33 — A discount is a charge, not an exemption

- **Context:** a room could be exempted from a charge type by a percentage (`room.Exempt`, `rooms.exemptions`), so an invoice billed internet at 50,000 instead of 100,000 and nothing showed the discount. The owner wants every amount, discounts included, to be a charge, so a discount shows on the invoice and in the totals by type.
- **Chosen:**
  - **No exemptions.** `Room.Exempt`, `Room.Exemptions`, `InvoiceService.ExemptAsync` and the `rooms.exemptions` column are removed. Invoices bill every per-room, per-person and metered charge at full price.
  - **A discount is a negative charge** of the type it lowers, added to the tab like any credit: "Room 1 pays half the internet" is internet 100,000 on the invoice plus a charge of internet −50,000 with a note.
  - **A discount that repeats is the app's job:** the app adds it to the tab before each invoice it makes for that room; the service keeps no standing discount (ADR-18).

## ADR-34 — Names in two parts

- **Context:** a person had one `Name`, and an ID card, a residence registration and a lease party each had one full name. The owner wants every person's name in two parts, and a way to change a person's name.
- **Chosen:**
  - **Two parts everywhere a person is named:** `LastName` (the family name, such as "Tran") and `FirstName` (the given name with any middle name, such as "Van An"). This holds for `Person`, `IdentityCard`, `ResidenceRegistration` and `LeaseParty`. Both parts are required and stored encrypted, each in its own column (`last_name`, `first_name`). Names of areas, rooms and charge types are not people's names and keep one `Name`.
  - **`person.Rename(lastName, firstName)`** (`PersonService.RenameAsync`) changes the name the owner uses for a person. The papers they keep do not change: an ID card, a registration and a lease keep the name printed on them.
  - **`Owner` and `Tenant` are declared the same way:** each has an ordinary constructor that passes the id and both name parts to `Person`.

## ADR-35 — A lease names its owner and tenant and points to its room

- **Context:** a lease called its two parties `Landlord` and `Renter`, while the rest of the project says owner and tenant. It also kept the room as text (`Premises`, such as "Room 2, 12 Riverside Street") next to the room's id, so the same fact was stored twice and the text could not be looked up.
- **Chosen:**
  - **One word for each role:** the parties written on a lease are `Owner` (party A) and `Tenant` (party B), in code, in columns (`owner_last_name`, `tenant_phone`…) and in docs. "Landlord" and "renter" are not used.
  - **The room is a link, not text:** `Premises` is removed. A lease points to its room with `RoomId`, set when it is signed; the room's name and the area's address come from the room.

## ADR-36 — A lease sets the room's rent and deposit

> The area no longer keeps `RentTypeId` and `DepositTypeId`: the caller names the two types when signing, and `room.SetPrice` takes any per-room or manual type again; rule 119 is gone (ADR-38).

- **Context:** the rent on a lease and the room's rent were two numbers that could differ: the owner set the room's price by hand, and the lease only recorded what the paper said. The owner wants what is signed to be what is billed, and a new lease to be the only way to change the rent or the deposit.
- **Chosen:**
  - **Every area knows its rent and deposit types.** The area makes its default types itself when it is created ("Rent" per room, "Deposit", "Paperwork" and "Late payment" manual) and keeps the ids of the first two (`Area.RentTypeId`, `Area.DepositTypeId`; columns `rent_type_id`, `deposit_type_id`).
  - **Signing sets both:** `owner.SignLease` puts the lease's `MonthlyRent` and `Deposit` into the room's own prices for those two types. A renewal is a new lease, so it replaces them; when a lease ends, the room keeps them until the next one.
  - **No hand-set rent or deposit:** `room.SetPrice` refuses the rent and deposit types (rule 119). It still sets a room's own price for other per-room types (internet) and now also a room's own default for manual types.
  - **A manual charge without an amount** takes the room's own amount first, then the type's price: adding the deposit with no amount bills the lease's deposit; nothing at all is rule 318.
  - Rule 319 now reads "only a per-room or manual charge type can have a room's own price".

## ADR-37 — Removing a room

> Rooms are found by code, and a removed room's code can be taken again (ADR-41). A removed room is deleted for good two years later by the purge (ADR-43). A room with a draft is not removed until the draft is issued or removed (ADR-54).

- **Context:** a room can be pulled down or merged into another, and there was no way to take it out of use. Its invoices, charges and leases still matter, and the database refuses to delete a room that other rows point to (ADR-25).
- **Chosen:**
  - **A room is removed, not deleted:** `room.Remove(removedOn)` (`RoomService.RemoveRoomAsync`) sets `RemovedOn` (`rooms.removed_on`). Its invoices, charges, payments and leases stay as they are and still show the room.
  - **Only when nobody lives there** (rule 120). Moving out settles the room and ends its lease, so an empty room has nothing waiting.
  - **Its meters go with it:** the room's meters and their readings are deleted. Invoices keep the readings they billed in their meter segments.
  - **A removed room takes nothing new** (rule 121): no lease, resident, meter, price, charge or invoice. Paying its invoices, writing notes on them and cancelling a charge still work.
  - The room's name stays taken in its area.

## ADR-38 — Signing names the rent and deposit types

> The caller no longer names the two types: signing finds them by name, and hand-set rent and deposit are refused again (ADR-40).

- **Context:** ADR-36 made every area keep the ids of its "Rent" and "Deposit" types (`Area.RentTypeId`, `Area.DepositTypeId`) so signing a lease knew where to put the rent and the deposit. The owner finds the two extra fields pointless: the types already exist in the area's list, and every charge type should be removable like anything else.
- **Chosen:**
  - **No remembered types:** `Area.RentTypeId`, `Area.DepositTypeId` and the columns `rent_type_id`, `deposit_type_id` are removed. A new area still starts with "Rent" (per room), "Deposit", "Paperwork" and "Late payment" (manual).
  - **The caller names them:** `owner.SignLease(room, tenants, lease, rentTypeId, depositTypeId)` (`RoomService.SignLeaseAsync`) sets the room's own price for the first to the lease's `MonthlyRent` and for the second to its `Deposit`, through `room.SetPrice`. The app passes the area's "Rent" and "Deposit" types.
  - **`room.SetPrice` takes any per-room or manual type again;** rule 119 (no hand-set rent or deposit) is gone and its number is not reused. The rent is still per room: invoices bill it every period, and the deposit stays a manual charge the owner adds to the tab.

## ADR-39 — Whatever is added can be removed

> RENT and DEPOSIT cannot be removed, and a removed area's code can be taken again (ADR-41). Removed rooms and areas are deleted for good two years later by the purge (ADR-43).

- **Context:** most things could be added but not taken away: a document typed wrong, a meter installed on the wrong room, a reading of 1,900 instead of 190, a payment recorded twice, a charge type no longer used. The owner wants every model to have its removal, with rules that block it only when something still depends on it.
- **Chosen:** one removal per addition, each a use case with one audit line. Rows are deleted, except areas and rooms, which keep their invoices and are only taken out of use.

  | Added with | Removed with | Refused when |
  | --- | --- | --- |
  | `AddAreaAsync` | `area.Remove(removedOn)`: sets `RemovedOn` (`areas.removed_on`); takes no new room or charge type (123); the name stays taken | a room of it is not removed (122) |
  | `area.AddChargeType` | `area.RemoveChargeType(id)`: the row is deleted, the defaults included | a meter measures it, or a charge of it is on a tab or a draft (314) |
  | `room.SetPrice` | `room.RemovePrice(typeId)`: the area's price applies again | the "Rent" or "Deposit" type, which only a lease sets (125, ADR-40) |
  | `room.AddMeter` | `room.RemoveMeter(id)`: deleted with its readings | its usage is on a draft or an issued invoice (327): replace it instead |
  | `meter.Record` | `room.RemoveLastReading(meterId)` | the meter is retired, it is the install reading, or the reading is on a draft or an issued invoice (328) |
  | `room.CreateInvoice` | `room.RemoveDraft(id)`: the owner's charges go back to the tab | the invoice is issued or voided (303): void it instead |
  | `invoice.Pay` | `invoice.RemovePayment(id)` | no such payment (309) |
  | `person.AddDocument`, `owner.SignLease` | `person.RemoveDocument(document)`; the use case removes it for every holder and deletes it with its files | a lease in force (110); the last phone of the owner (201) or of a tenant on a lease in force (111) |
  | `document.AddFile` | `document.RemoveFile(id)`; the app deletes the stored copies | no such file (215) |
  | `AddTenantAsync` | `tenant.Remove()`: deleted with their ID card, registration and contacts; their leases stay with the owner | they live in a room (204) or are on a lease in force (205) |
  | `AddOwnerAsync` | `owner.Remove()`: deleted with their contacts | they have an area or a tenant (206) |

  - **A charge keeps its type's id and name** after the type is removed: `charges.charge_type_id` has no foreign key any more. A room's own price for a removed type stays stored but is not shown or used.
  - **Checks that need every room** (charge type in use, rooms still in use, an owner's areas and tenants) are made by the Application ring in the database, like name uniqueness; the domain repeats them on what it has loaded.
  - **A charge is cancelled, not deleted** (ADR-21), and a resident moves out; both already existed. A lease is ended before it can be removed.
  - Rule 303 now reads "only a draft invoice can be issued or removed".

## ADR-40 — Rent and deposit are found by name

> Signing now finds the types by their codes RENT and DEPOSIT, which never change and cannot be removed; rule 124 is gone (ADR-41).

- **Context:** after ADR-38 the app had to pass the ids of the rent and deposit types when signing (`SignLease(room, tenants, lease, rentTypeId, depositTypeId)`), next to a lease that already holds the rent and the deposit. The owner wants the call without them, and the charge types' names and methods to stay free.
- **Chosen:**
  - **By name:** `owner.SignLease(room, tenants, lease)` (`RoomService.SignLeaseAsync`) puts the lease's `MonthlyRent` and `Deposit` into the room's own prices for the area's types named "Rent" and "Deposit", case ignored, like every charge type name. No id is stored and no method is added.
  - **Both types are needed to sign:** an area that removed either one cannot sign a lease (rule 124) until a type of that name is added again.
  - **Only a lease sets them again:** `room.SetPrice` and `room.RemovePrice` refuse the "Rent" and "Deposit" types (rule 125, which replaces the old 119); a new lease is the only way to change the rent or the deposit, as ADR-36 first decided.

## ADR-41 — Codes for areas, rooms and charge types

- **Context:** the owner and the app talk about "room 2" in many ways, and ids are long strings no one should type. The owner wants a short, readable key for each place and kind of money, so the LLM copies it straight from a message ("AT1_P1 electricity 1950") and makes fewer mistakes.
- **Chosen:**
  - **A code and a full name:** an area, a room and a charge type each have a `Code` (the key, such as "AT1", "P1", "ELEC") and a `Name` (the full name, such as "Riverside 1"). The name is required, may be shared by two rooms, and can be changed (`Rename`). Ids stay inside the service as primary and foreign keys; the code is only what the app sends.
  - **The format:** 1 to 10 letters A to Z and digits, stored in capitals and found whatever the case (`Codes.Check`). A room is written with its area's code, "AT1_P1"; the underscore joins them and is never part of a code (`Codes.Split`). Anything else breaks rule 126.
  - **Unique among what is in use:** an area code among the owner's areas in use (109), a room code among the area's rooms in use (101), a charge type code within its area (311). A removed area's or room's code can be taken again; a lookup by code finds only what is in use. Partial unique indexes back the first two in the database.
  - **Codes can change:** `area.ChangeCode`, `room.ChangeCode`, `area.ChangeTypeCode`. Everything links by id, so old invoices simply show the new code. The app must not keep a code for long (a reminder looks it up again each time).
  - **RENT and DEPOSIT are fixed:** a new area starts with RENT "Rent", DEPOSIT "Deposit", PAPERWORK "Paperwork" and LATE "Late payment". Signing a lease puts its rent and deposit on the types coded RENT and DEPOSIT; their codes never change and they cannot be removed (329). Their names can change, such as into the owner's language. Rule 124 (a missing rent type) can no longer happen and is gone.
  - **What the app sends:** an area by its code, a room by its full code, a charge type by the area's (or the room's) code and its own, a meter by its room and its charge type (one in use per type), a draft by its room and period, an issued or voided invoice by its number. A charge on the tab, a payment, a person, a document and a file keep their ids: the LLM reads them from a read call and passes them back, and the owner never sees them.
  - **Draft notes:** `WriteNote` reaches invoices by number, so a note goes on an issued invoice; a draft is remade often and its note would be lost anyway.

## ADR-42 — Two tiers of use cases: workflows and small tasks

- **Context:** with one action per call (ADR-18), the LLM had to pick and order many small calls: taking in a tenant was ten calls, billing an area one call per meter and per room. A forgotten step (the deposit) went unnoticed, and a failure halfway left half the data saved. The owner wants fewer, bigger calls the LLM can choose easily, and the small ones kept for corrections.
- **Chosen:**
  - **Tier 1, workflows** (`Housing.Application/Workflows/`): one call does a whole job the way the owner says it, and may loop over what the request points to. `BillingWorkflow.BillAreaAsync` records the readings and amounts given per room, then drafts every room with a lease in force; `IssueAreaAsync` issues every draft of an area for a period, numbered in room-code order.
  - **Tier 2, small tasks** (`RoomService`, `PersonService`, `InvoiceService`): one action on one thing, such as fixing a room's reading. Each public method finds what it needs, runs one step and saves; the step itself (`RecordReading`, `AddCharge`, `CreateInvoiceAsync`, `Issue`) is an internal method that the workflows call too.
  - **The app sees both:** the workflows for the usual jobs, the small tasks for anything else and for corrections.
  - **Check everything, then save once:** a workflow runs every step on the loaded data, collects every rule broken instead of stopping at the first, and saves only when there is none. Otherwise it throws `WorkflowException` (401) with every problem: where (such as "AT1_P3 ELEC") and the rule (a domain rule such as 325, or a workflow rule such as 402). Nothing is saved.
  - **Audit:** one line per room a workflow changed, named after the workflow ("BillArea"); a small task still writes one line.
  - **Billing an area** (`BillAreaAsync(area, year, month, readOn, lines)`): it bills only the rooms the data is given for. `lines` maps a room code inside the area ("P1") to its lines: for a metered type the meter's new reading (a whole number), usage running from the last billed reading as before; for another type an amount put on the room's tab with a note. A room with no meter is given with no lines ("P5": []). A room given must have a lease in force (403) and no invoice for the period yet: a draft is removed first, with any wrong reading (404); an issued one is final, and a final invoice still uses `CreateInvoice` (405). Readings not given must have been recorded before (325). The result shows every room with a lease in force: its draft (made now, or made earlier and sent again unchanged), its invoice already issued, or "no data yet", which is not an error. Rooms without a lease and without data are left out.
  - **Later:** taking tenants in and seeing them out became workflows too; renewing and changing residents stay small tasks (ADR-44).

## ADR-43 — Data is kept two years at most

> A removed room's invoices are checked one by one, and its leftover drafts go with it: a draft is not owed yet (ADR-53).

- **Context:** a removed room or area stayed in the database forever with its invoices, and so did every paid invoice, reading, ended lease and audit line. The owner does not want data, personal data above all, kept without end, in the database or in its copies.
- **Chosen:**
  - **Two years, everywhere:** `RetentionWorkflow.PurgeAsync(owner, today)` deletes, in one save, what was finished before the day two years earlier: invoices paid in full or voided whose period ended before it (items and payments with them); charges cancelled on a tab and added before it; meter readings older than it, keeping the newest of them as where the next usage starts, and meters retired before it; leases that ended before it; tenants who live nowhere and whose every lease ended before it, with their papers; rooms removed before it with nothing owed and nothing on their tab, with their invoices; areas removed before it once all their rooms go; audit lines older than it.
  - **Owed is kept:** an issued invoice with a balance, a draft and a charge still on a tab stay, however old, and keep their room.
  - **A tenant who never signed a lease** has no date to count from and stays until the owner removes them (ADR-39).
  - **No port of its own:** the purge finds and deletes through the same repositories as the commands, each holding the finders for what it keeps (old invoices in `IInvoiceRepository`, removed rooms, waived charges and meters in `IRoomRepository`, removed areas in `IAreaRepository`, ended leases in `IDocumentRepository`, tenants gone in `IPersonRepository`, old lines in `IAuditLog`).
  - **The app runs it once a month** and writes one "Purge" audit line. Invoices keep their own copy of the readings they billed, so deleting old readings changes no invoice.
  - **Copies follow the data:** the purge returns the path of every copy of each deleted file (server, backup, cloud), and the app deletes them at the same time. No archive is exported before a purge (this replaces the earlier plan of three years and an Excel archive).
  - **Backups:** the database is backed up daily and each backup is kept 30 days, so purged data is gone from every backup within a month and nothing lives longer than two years and a month.

## ADR-44 — Taking tenants in and seeing them out

> One person moves in or out with a small task only while the room has a lease in force, and not a tenant on that lease while others stay (ADR-53). The final draft gives the whole deposit back on a line of its own (409, ADR-55).

- **Context:** after the billing workflows (ADR-42), the owner asked which other workflows are worth having. A workflow pays off where a job has many steps in a fixed order and a missed step costs money. Moving in (about ten small calls) and moving out (about seven) are such jobs; renewing a lease (end it, sign a new one), changing who lives in a room (one move) and setting up an area (once) are not.
- **Chosen:**
  - **Only two more workflows**, in `TenancyWorkflow`; everything else stays a small task. The app's LLM then chooses among four workflows (bill an area, issue an area, take in, move out) and the small tasks for corrections.
  - **Taking in** (`TakeInTenantAsync(room, movedInOn, tenantIds, newcomers, lease, lines)`), called on the move-in day: new tenants with their phone and ID card, the lease signed (102, 104; RENT and DEPOSIT take its rent and deposit), every meter read that day, the lease's deposit added to the tab by itself with the owner's other amounts (such as PAPERWORK), everyone on the lease moved in, and the move-in draft made. The owner reviews and issues it as before.
  - **Moving out only on the last day of a period**, the day before the collection day (406): the rent of a period is paid at its start and is not given back, so there is no early move-out mid-period.
  - **Moving out in two calls**, so the owner sees the money before paying a deposit back: `PrepareMoveOutAsync(room, lastDay, lines)` records the readings, puts the lease's deposit back on the tab as a negative DEPOSIT charge (once), adds the owner's amounts (a repair), and makes the final draft of the period (new usage and the tab); a draft already there must be removed first (404). `MoveOutAsync(room, lastDay, reason, note)` needs that draft (407) and every earlier invoice paid (408), issues it, records the settlement for exactly what is left (from the tenant, or back to them), writes the note, moves everyone out and ends the lease.
  - **Same safety as every workflow:** steps run in stages (people, lease, readings and money, moves, draft); every rule broken in a stage is reported and nothing is saved. One audit line per room.

## ADR-45 — The app's questions and the gRPC entry

> An eighth question, `GetEverything`, returns all the owner's data for the workbook (ADR-59). The owner's id rides in the "owner-id" header of each call, not in its message (ADR-46). `ListIssuedAsync` became `ListUnpaidAsync`, which filters in the database, and `CodesAsync` takes the rooms an answer names (ADR-47).

- **Context:** the service only changed data; the app also needs to answer the owner ("who still owes?", "what runs out soon?") and to learn the ids it passes back (a charge on the tab, a payment, a tenant). Before the gRPC entry is built, the owner settled who calls the service and how it knows the owner.
- **Chosen:**
  - **Seven questions** in `QueryWorkflow`, a first-tier workflow (ADR-42), since each question reads across rooms, people and invoices; the small-task services keep only commands. Each answers one kind of question, changing nothing and writing no audit line: `ListAreas`; `GetArea` (charge types and prices, rooms in use with residents, which are let); `GetRoom` (residents, lease in force, meters and readings, tab, drafts and issued invoices); `GetInvoice` by number and `GetDraft` by room and period; `ListUnpaid` (optionally of one area, optionally only those late on a day); `ListExpiring` (leases in force by contract end, residence registrations and ID cards, between two days); `ListTenants` (with their papers and room, optionally of one area).
  - **The same repositories as the commands**, with a few reads added where they belong (`IAreaRepository.ListAsync`, `IRoomRepository.ListAsync` and `CodesAsync`, `IInvoiceRepository.ListIssuedAsync`, `IPersonRepository.ListTenantsAsync`); no separate read port. `QueryWorkflow` is given no unit of work (the port that saves), so it can never save.
  - **The owner on every call:** each request carries `owner_id`, as the services already do; the app keeps which Telegram account is which owner. Housing knows nothing of Telegram, and a second landlord needs no change.
  - **Who may call:** the service listens only on the internal Docker network, with no published port and no key; the bot app is its only caller.
  - **Personal data:** the answers hold names, phone numbers and papers for the app; the app keeps them away from the LLM (security rules).

## ADR-46 — The gRPC API

> The gRPC health service is for the bot app; in Docker, the service waits for PostgreSQL's own health check instead (ADR-48).

- **Context:** the use cases were done and tested; the app needs to call them. Before building the entry point, the owner settled how the app reaches the service and how the service knows the owner, after comparing with how large services carry a signed-in user.
- **Chosen:**
  - **Contracts** in `services/housing/protos/housing/v1/`, package `housing.v1`, shared with the app: `types.proto` (the messages), `workflows.proto` (tier 1: `Billing`, `Tenancy`, `Retention`, `Queries`) and `tasks.proto` (tier 2: `Rooms`, `Invoices`, `People`), one RPC per use case method with the same name. Moving one tenant in or out is `Rooms.MoveTenantIn` / `MoveTenantOut`, so it is not mistaken for `Tenancy.MoveOut`.
  - **Text on the wire:** amounts and prices are decimal text ("1500000", "-3500.5", no thousands separator, no currency), since protobuf has no exact decimal; days are "yyyy-MM-dd"; areas, rooms and charge types go by code, issued invoices by number (ADR-41); charges, payments, people, documents and files by id, which every reply carries. A field that does not parse is INVALID_ARGUMENT naming the field. New documents and files get their ids in the API.
  - **The owner in a header:** the app puts the owner's id in the `owner-id` header of every call, as large services carry the signed-in user, so the LLM that fills a call's message never sees or picks an owner. A missing or bad header is UNAUTHENTICATED. `People.AddOwner` is the one call without it: it makes the owner and returns the id.
  - **Each service makes its own owner id:** Housing keeps making the owner's id; the app keeps which Telegram account is which owner in each service (Telegram 123456 → housing 0193…). Housing knows nothing of Telegram.
  - **Who may call:** only the internal Docker network, with no published port and no key (ADR-45). The service listens on plain HTTP/2 at `localhost:5000` by default; Docker sets the address it listens on inside the network.
  - **Errors** (`ErrorInterceptor`): a rule whose name ends in "NotFound" is NOT_FOUND; any other rule FAILED_PRECONDITION; both carry an `ErrorInfo` detail (reason = the rule's number, domain "housing", metadata "explanation"), and the status message holds the facts. A workflow's problems (401) are listed in a `PreconditionFailure` detail, one violation each (type = rule, subject = where, such as "AT1_P3 ELEC"). Two calls saving the same code at once is ABORTED, to try again: the unit of work turns PostgreSQL's unique-index error into `SaveConflictException`, an Application port error, so the API knows nothing of the database. Anything else is a bug and stays INTERNAL.
  - **Wiring** (`HousingSetup`): one database context per call, shared by the repositories, small tasks and workflows of that call, so a workflow saves once. The connection string (`ConnectionStrings:Housing`) and the field key (`Housing:FieldKey`, 32 random bytes in base64) come from user secrets on the laptop and the environment on the server; the service will not start without them.
  - **Migrations:** the schema comes from EF Core migrations in `Housing.Infrastructure/Database/Migrations`, starting with `Initial`; they are generated code, so no style rule applies to them. The service applies them when it starts (one instance on one server). The database tests build their schema by running them, and a test fails if the model changed without a new migration.
  - **Health:** the standard gRPC health service answers SERVING while the database answers, for Docker's health check.
  - **`IssueArea` returns room codes** with the invoices it issued, like `BillArea`, so the app can say which room got which number.
- **Tests:** real gRPC calls to the service started in memory over PostgreSQL in Docker: the header, a tenant taken in end to end, another owner's room NOT_FOUND with rule 108, a workflow's problem list, a bad day, the health check; and the conversions (enums both ways, amounts, days).
- **Not yet:** the Dockerfile and the compose file, and the bot app.

## ADR-47 — Load once, filter in the database

- **Context:** a review of the data paths found two costs that grow with use. Billing an area loaded each room for its checks, then the invoice step loaded the same room again; preparing a move-out did the same. "Who still owes?" loaded every issued invoice of the owner, paid ones included, and the code of every room, then filtered in memory, so it read more each year.
- **Chosen:**
  - **One load per room:** a workflow loads a room once (`LoadForInvoiceAsync`), checks it, applies the lines, then calls `room.CreateInvoice` on what is in memory. The small task `CreateInvoice` does the same in one place. The workflows no longer take `InvoiceService`; numbering an invoice stays the shared static step `InvoiceService.Issue`.
  - **The database filters unpaid invoices:** `IInvoiceRepository.ListUnpaidAsync(owner, area?, overdueOn?)` returns only issued invoices whose items and payments do not add up, due before the day when one is given; the paid ones never leave PostgreSQL.
  - **Only the codes an answer needs:** `IRoomRepository.CodesAsync(owner, roomIds)` returns the codes of the rooms the answer names (the unpaid invoices', the leases', the tenants' homes, the issued drafts'), still only the owner's.
  - **One query per collection (2026-12-09):** a load that includes several collections runs as split queries (`QuerySplittingBehavior.SplitQuery`), so a room's rows do not multiply (meters x readings x charge types x residents). A gRPC call runs in its owner's transaction with the owner lock (ADR-50), so the queries of one load see the same rows. Every EF Core warning fails the database and API tests.
- **Not measured:** this follows the data paths, not a benchmark; nothing was slow yet.

## ADR-48 — Docker on the home server

- **Context:** the housing service and its database need to run on the Ubuntu home server, with the daily backups kept 30 days (ADR-43) and the service reachable only by the app (ADR-46). Later services (Finance, Life...) will join the same server.
- **Chosen:**
  - **One compose file** (`compose.yaml` at the repository root) with `postgres`, `housing` and `backup`; the bot app and later services join it. Secrets come from the server's `.env` (names in `.env.example`).
  - **One PostgreSQL, one database per service:** a single PostgreSQL 18 container; each service gets its own database and login, which owns only that database (`deploy/postgres/init-databases.sh`, run on an empty volume). Less memory and one place to back up and upgrade, while each service still keeps its own data (ADR-02).
  - **Built on the server:** `git pull` then `docker compose up -d --build`; no image registry and no deploy secret on GitHub. The housing image builds from the repository root (shared build settings), publishes in Release and runs as a user without root.
  - **No published port:** the services and PostgreSQL share the `backend` network, marked internal, so they reach neither the internet nor the LAN. Looking at data goes through `docker compose exec postgres psql` on the server.
  - **Backups** (`deploy/backup`): once a day at `BACKUP_AT` (03:00 by default, in the server's time zone), or at start when that time has passed and today is not done, `pg_dump` writes each database to the server's `BACKUP_DIR`; a dump counts only once the whole archive reads back (`pg_restore --file=/dev/null`; a cut file may still list its contents) and it is renamed into place. A day is marked done only when every dump, the clean-up and the cloud copy worked and the mark is written; a failed run is tried again every 30 minutes, reusing a good dump of the day (a dump whose replacement failed is marked stale and made again). Dumps of earlier days still on the server are checked and copied too, so the cloud catches up after an outage; one that no longer reads back is renamed `.damaged`, never uploaded (its cloud copy stays) and fails that one run only. `backup.sh now` makes fresh dumps and clears the day's mark. A lock lets one backup run at a time, scheduled or by hand. Dumps older than 30 days are deleted there and in the cloud; the cloud clean-up waits until today's dumps are there. `deploy/tests/backup.sh` checks all this in CI, against a local crypt remote.
  - **Cloud copy through rclone, set up by the owner:** the code knows only the remote's name (`BACKUP_REMOTE`), so the cloud can change without a code change. The remote is an rclone `crypt` remote, which encrypts the whole file and its name, so the cloud provider reads nothing; personal fields are encrypted inside the dump as well. Each database has its own folder in the remote (`backup:housing/`, later `backup:finance/`), so one service's copies are found, restored or removed apart from the others'; one remote and one pair of crypt passwords serve them all (a remote per service would repeat the setup for no gain with a single owner).
  - **The cloud expires copies too** where it can (an S3 Lifecycle rule on the remote's root prefix, covering every database's folder, with noncurrent versions when the bucket keeps versions), so retention holds while the server is off.
  - **Restore into a new database:** `housing_restore` is made closed to other logins (`REVOKE ALL ... FROM PUBLIC`, as at setup), filled by `pg_restore --single-transaction`, checked (access and data), then swapped in by renaming with the service stopped; the database in use is never half restored.
  - **Keys kept outside the server:** the field key and the crypt passwords, in the owner's password manager; a backup is useless without them.
- **Tried:** the stack built and ran on the laptop with throwaway secrets: the migration applied as the `housing` login, a dump held every table, the copy went through a crypt remote and an old copy was deleted; a failed dump and a failed copy left the day unmarked and a retry only copied; a second run waited on the lock; a dump cut in half was dumped again rather than reused; a failed clean-up or mark failed the run; a damaged earlier dump failed one run and not the next; a restore into a new database kept the access of the one in use (another login could open neither), was swapped in, and the service came back.
- **Not yet:** a failed backup only shows in `docker compose logs backup`; the bot app will tell the owner. The image has no gRPC health probe; the bot app checks the service.

## ADR-49 — The bot keeps the files, the service keeps the data

> The service now records each invoice image's filename and path after the bot saves it (ADR-52).

- **Context:** the owner wants every issued invoice kept as a PNG image. ADR-20 had the housing service encrypt and store each document file itself; that part was never built. The owner decided the housing service keeps data only, and the Housing bot, which makes or receives every file, stores it.
- **Chosen:**
  - **The service never handles a file's bytes:** it receives, writes and reads no file, only data.
  - **The Housing bot stores every file:** the scans the owner sends (ID card, residence registration, lease PDF) and the invoice images it draws, on the server, with their backup and cloud copies.
  - **Document files keep their record in the service:** the bot encrypts each scan, names it after its id (ADR-25), stores it, then records it with `document.AddFile` (type, size, SHA-256) and each copy with `AddLocation`, as before. The purge still returns every copy of each deleted file, and the bot deletes them (ADR-43).
  - **Invoice images belong to the bot alone:** once an invoice is issued, the bot draws it as a PNG from the invoice's data (lines, readings, totals, due day) in the owner's language and stores it. The service does not know the image: not when it was drawn, how often, or which one is current. Drafts may be shown as images in chat; they are not stored.
  - **An invoice image carries no personal data:** the area's name, the room's code, the period, the invoice number, the lines, readings, total and due day, never a person's name or phone. So it may be sent over Telegram, and it is stored unencrypted.
- **Settled since:** how the bot names its invoice images and deletes them when the purge removes their invoice (ADR-52).

## ADR-50 — One call at a time for each owner

- **Context:** each call loads what it needs, checks the rules, then saves. Two calls of one owner at the same moment both checked before either saved: two payments of the whole balance both passed the "never past the balance" rule (306), and two issues counted the same invoice number (ADR-24), which nothing in the database refused.
- **Chosen:**
  - **The calls of one owner wait for each other:** every call with an `owner-id` header runs in one transaction that first takes a PostgreSQL lock for that owner (`pg_advisory_xact_lock`), held until it commits or is undone (`OwnerLock`, run by the API's `OwnerLockInterceptor`). The next call loads only once the previous one is saved, so it checks the rules against it. Other owners never wait; `AddOwner` has no owner and takes no lock.
  - **The database refuses a number twice:** invoices keep their owner (`invoices.owner_id`, filled from the room's area when an invoice is first saved), and a unique index on owner and number refuses a second invoice with an owner's number. If it ever fires, the call is undone and answers ABORTED, to try again (ADR-46).
  - The lock sits in the API, which wires the rings; the use cases and their rules do not change.
- **Tried:** five payments of the whole balance at once: one is taken, four get 306; issuing two rooms at once gives 001 and 002. Without the lock, two payments passed and the second issue was refused by the index.

## ADR-51 — Changing the field key

- **Context:** personal fields are encrypted with one field key (ADR-23), and it could not be changed: a key that leaked would stay in use.
- **Chosen:**
  - **One command changes it, all at once:** with the service stopped, `rotate-field-key` reads every encrypted value with the key in use and writes it again with `Housing:NewFieldKey`, in one transaction: it all changes or nothing does. A wrong old key, or a key already changed, changes nothing. The columns are found from the model (every text or date stored as bytes through the cipher), so a new encrypted field is included without a change. The database always holds one key; values carry no key number.
  - **Steps** in `docs/operations.md`: make the new key, keep it in the password manager, run the command, put the new key in place of the old one, start the service, take a backup.
  - **The old key is kept 30 days more** in the password manager, because the backups taken before the change are encrypted with it; it is deleted once the last of them is gone (ADR-48).
- **Tried:** a key changed and changed back: afterwards no stored value opened with the old key, then every field read as before; a wrong old key left every value as it was.

## ADR-52 — Housing records the issued invoice image location

- **Context:** the bot draws and stores the PNG of each issued invoice, and the service knew nothing of it (ADR-49). The owner wants Housing to keep where the saved image is, next to its invoice.
- **Chosen:** the app draws the issued invoice from Housing's data and saves the PNG in a folder. Once the file is written, it sends the filename and the path to Housing, which stores both on that invoice. The app still stores the image itself; the service never handles its bytes.
- **Cost:** one more call after the file is written, so a file can exist whose location was never recorded; the app must be able to send it again.
- **Built with the bot's bills:**
  - **The call:** `Invoices.RecordImage(number, file_name, path)` keeps both on an issued invoice; sent again, it replaces them, so the image can be drawn and sent again. A draft or a voided invoice is refused (304). The `Invoice` message shows them as `image_file_name` and `image_path`.
  - **The names:** the file is the invoice's number, such as `2026-12-001.png`, in a folder named after the number's month, such as `2026-12`, inside the app's folder of invoice images: `invoices` next to the workbook (ADR-62). The path Housing keeps is that month folder, so the images can move with their folder.
  - **What it shows:** the area's name, the room's code and the invoice's number, the day it was issued and the day it is due, each line and the total, in the owner's language; no person's name or phone and no bank details.
  - **In chat:** once issued at the button, each invoice is drawn, recorded and sent to the owner as a picture. If one fails, the invoice stays issued and the bot says so; "send me invoice 2026-12-001" (or a room, for its last one) draws and sends it again.
  - **The purge** returns the images of the invoices it deletes as `invoice_images` ("2026-12/2026-12-001.png"), for the app to delete.

## ADR-53 — Leaving a room

> The last person also stays while a voided month was not made again (ADR-55).

- **Context:** the `MoveOut` workflow refused a room with an unpaid invoice (408), but the small task that moves one person out checked nothing: the last one could leave an unpaid room, and the tenant who signed the lease could leave the others behind. A person could also be put in a room with no lease, which can never be given back. And the purge added up a removed room's balances: an invoice the tenant still owed and one the owner still owed back came to 0, and both were deleted.
- **Chosen:**
  - **Giving a room back is the `MoveOut` workflow** (ADR-44): the room is settled, everyone moves out and the lease ends.
  - **`MoveTenantIn` and `MoveTenantOut` add and take out one person**, such as someone who shares the room or was put in the wrong one, and only while the room has a lease in force (128).
  - **A tenant on the lease does not leave the others behind** (129). When others stay, the room is given back, then they sign a new lease and move in again. Who is on the lease is read from the papers the tenant keeps (ADR-20); no field is added.
  - **The last person leaves only a settled room** (127): every issued invoice is paid, whichever way the money goes, and no charge of the owner waits on the tab or on a draft. The rule sits in the domain, so the workflow follows it too, and a charge added after the final draft is caught. Anyone else leaves whatever the room owes.
  - **A draft is not owed:** a draft with only worked-out charges (rent, usage) stops nobody, and the purge deletes it with its removed room.
  - **The purge checks each invoice:** a removed room goes only when every issued invoice is paid and its tab is empty. An invoice can be unpaid again after the move-out when a payment recorded by mistake is removed.

## ADR-54 — A month is closed once

> A move-in draft made again keeps its move-in day (ADR-55).

- **Context:** a draft starts from the last issued reading, so two drafts of one room did not know about each other: with readings 100, 110 and 130, November and December billed 40 units instead of 30, and a move-in draft not issued yet made the tenant pay for the empty room. An invoice voided and made again took the latest reading, or could not be made at all when the next month was already issued: its usage was never billed.
- **Chosen:**
  - **One draft per room** (330): while a draft waits, the room takes no draft of another period and no new reading, none of its invoices can be voided (the draft was made next to them), and it cannot be removed (nothing could take the draft away later). Issue it or remove it first, so issuing leaves only the official invoice.
  - **The closing reading of a month does not move:** what the meter shows later is the next month's. An invoice made again after a void stops at the reading the voided one stopped at, even when later months are issued, and those do not change. A draft made again stops where the draft it replaces did. A month without usage closes too. Each charge type closes on the day it was read, and a meter installed after that day is not on the month.
  - **The wrong invoice is the one made again** (331): while a voided month is not billed again, the room takes no invoice of a later month, so each month keeps its own usage. A month is billed when every per-room and per-person charge of the voided invoice is on an issued invoice of that month, unless it can no longer be billed (its type was removed, nobody lives there), and no later invoice starts after usage only the voided one had; so this holds for rooms without meters, and for a month with two invoices.
  - **A new tenant starts clean:** a move-in invoice is not held back, nor are the months after it, and they never bill what a meter measured before the move-in day, also on a meter taken out while the room was empty. A move-in invoice made again marks the meters that were in the room on that day. The invoice keeps that day (`Invoice.MovedInOn`): a move-in on the collection day in a room without meters looks like any other month.
  - **The final invoice bills up to the last day:** `PrepareMoveOut` takes the latest reading even when that month's invoice was voided, and `MoveOut` refuses a draft that stops before it (407), because no later invoice would bill the rest to the tenant who leaves.
  - **A wrong reading** is corrected as before (ADR-39): remove it once no invoice uses it, record the right one, and the new invoice uses that. When the next month already starts from it, that invoice is voided first.
- **Stored:** only `Invoice.MovedInOn` (`invoices.moved_in_on`), empty on an invoice that is not a move-in. The closing reading is read from the voided invoice's own lines (`MeterSegment`).

## ADR-55 — The final draft and the move-in draft

- **Context:** `MoveOut` took any draft of the period, so a draft made with `CreateInvoice` was issued without the deposit on it. `PrepareMoveOut` took a smaller deposit already on the tab without a word, and gave the deposit back a second time when the final invoice had been issued by itself. The last person could leave with the small task while a voided month was not made again, and nothing asked for it any more. A move-in draft made again without its day, such as to take in a charge, became an ordinary invoice: the new tenant paid the whole period and the empty room's usage.
- **Chosen:**
  - **The whole deposit is given back, once** (409): the lines that give it back, on the final draft and on a final invoice of the same last day already issued, add up to the deposit written on the lease. A negative deposit line of another day does not count: it put a wrong charge right, belonged to the lease before a renewal, or was another tenant's. What the owner keeps is a charge of its own, so the invoice says why: deposit -3,000,000 and door repair +500,000, not deposit -2,500,000. Checked when the move-out is prepared and again when it is done; a lease without a deposit gives none back.
  - **The last person stays while a voided month was not made again** (331), when they leave with `MoveTenantOut`. `MoveOut` asks only for the months before the final one: an invoice of a later month, made by mistake for a tenant who was leaving, is voided and holds nobody. Someone who shares the room leaves as before.
  - **A move-in draft made again stays one:** without a day it keeps the day of the draft it replaces. Remove the draft first for an ordinary invoice. An issued move-in invoice that was voided is made again with its day given.
- **Not stored:** no field is added; the deposit is read from the lease and from the charges.

## ADR-56 — The Telegram app

- **Context:** Housing is ready and the owner needs a way to talk to it. Each specialist is its own Telegram bot (ADR-03), so the app must hold several bots without running and updating as many programs.
- **Options:** (a) one app that runs every bot; (b) one app per bot. For receiving messages: (a) the app asks Telegram (long polling); (b) Telegram calls the app (a webhook), which needs a public address.
- **Chosen:**
  - **One app runs every bot** (`apps/telegram`): one .NET worker, one container. Each bot has its own token and its own tools. The first is Housing, which the owner talks to directly until the Secretary exists.
  - **The app asks Telegram for messages:** nothing is opened to the internet. Telegram gives a bot's messages to one program at a time, so a bot runs in one place only, the laptop or the server.
  - **Its own database, `telegram`,** on the same PostgreSQL, with its own login and in the daily backup (ADR-48). It holds only what must survive a restart, such as the messages already taken.
  - **The same rings as a service** (ADR-05), with `Bot` as the entry project. The projects are named `TelegramApp.*`, because `Telegram.Bot` is the library. There is a `Domain` project once the app has a rule of its own.
  - **Only the owner, only in private:** a message from anyone else, or in a group, gets no answer. The log says that it happened, never what a message said nor who sent it.
  - **A message is taken before it is answered:** its number is stored first. If the app stops halfway the owner gets no answer and asks again; nothing is ever done twice. Telegram's numbers start again from a random one after a quiet week, so they are remembered for three days and never compared.
  - **The LLM decides nothing:** it turns a message into a command and writes the reply; code checks and runs the command. Every change waits for the owner's button, one button for all the changes of one message; a question is answered at once.
- **The LLM itself:** ADR-58.

## ADR-57 — What goes through Telegram and to the LLM

> The workbook is not sent through Telegram: it stays in a folder on the owner's machine (ADR-62).

- **Context:** the owner wants to bring data in by whatever is at hand: the Excel workbook, a photo, a list, a message. ADR-11 and ADR-22 let only the photo of an ID card or a residence registration through, so a typed phone number or a photo of a lease was not allowed.
- **Chosen:** names, contact details, ID numbers and papers, the lease included, may be sent to the bot and read by the LLM, as text, photo or file. The limits:
  - **One reading only:** the LLM gets a paper or a personal detail for that one reading, never in a later request; the bot's short memory of the conversation leaves them out. In an answer about a person, the code puts in the name and the phone.
  - **Read back first:** every field is shown to the owner and confirmed before it is saved.
  - **An ID number is shown with its last four digits only,** in chat and in the workbook the bot sends. A masked cell that comes back unchanged means no change.
  - **A paper leaves the chat:** its photo or file is deleted from the chat once it is saved, while Telegram still allows it (48 hours).
  - **The workbook is read by code,** never by the LLM. Housing keeps the data and the workbook is a view of it: the app shows what differs and saves what the owner confirms; an issued invoice never changes from it.
- **Cost:** Telegram and the LLM's provider see these details once. Chats with a bot are not end-to-end encrypted, so what the owner wants nobody else to see is not sent.
- **As before:** encrypted storage, the two years, and invoice images without personal data (ADR-23, ADR-43, ADR-49).

## ADR-58 — The LLM in the Telegram app

> Historical. ADR-91 retired this runtime. The replacement uses the model loop in ADR-92 and the provider selection in ADR-93. The monthly counter and short in-memory transcript below belonged to the old app.

- **Context:** the owner writes to the bot in their own words and language. The LLM has to understand them and speak for the bot, without making up a figure, at a known cost a month.
- **Chosen:**
  - **Claude Opus 5.5 for everything,** through its official library, behind the `ILlmProvider` port (ADR-06). The model and its prices sit together in the adapter. It runs at low effort: a message is short, and the code does the work.
  - **One call for one message:** the LLM answers in words, or names one of the commands it was offered. The code runs the command and writes that answer itself, so every figure, date and code comes from the code, and what a command found never goes back to the LLM.
  - **Fixed words are written once, in English, in the code** (`FixedWords`). The LLM translates them all together, once for each language the owner writes in, and the app keeps them in its database: the same words every time, also when the LLM is down or at its limit. A translation that loses a line, a figure's place or a command's name is refused; the words stay in English and it is tried again an hour later. There is no translation file in the repository.
  - **The bot follows the language of each message:** there is no setting for it. With every answer the LLM says which language it is in (words come as a JSON object, a command takes the language as its input), and the fixed words, `/status` included, follow the last one. Before the owner has written anything, also after a restart, it is the language of their Telegram, or else English.
  - **A limit for each month:** what each call cost is worked out from the tokens it used and added to the month in the database. At 80% the bot tells the owner, once. At the limit it stops asking the LLM until next month; `/start`, `/status` and buttons go on. The last call may go a little past the limit. The same limit is set in the provider's console, as a second guard.
  - **A short memory:** the last 20 messages, questions and answers, for at most 24 hours, so "and room 2?" is understood. Of a command it keeps the name only. It is kept in memory only, never stored, and gone after a restart. Numbers of nine digits or more (a phone, an ID card) are left out of it; messages that carry a paper or a person's details will be left out whole, with the task that reads them (ADR-57).
- **Cost:** a restart forgets the conversation. Amounts of nine digits or more are left out of the memory too, not out of the message being answered.
- **Not yet:** the commands that read and change the housing data. For now there is one, `show_status`.

## ADR-59 — The workbook shows the whole database

- **Context:** the workbook was a way to bring data in (ADR-57), and an export of every table was planned for later. The owner also looks at the database through it, so it must show all of it. The app could not read the owner's own papers, removed areas and rooms, voided invoices, cancelled charges, the room of an ended lease, or the audit log.
- **Options:** (a) one question that returns everything the service keeps for the owner; (b) a new question for each missing piece, put together by the app; (c) the app reads the housing database itself, which breaks ADR-02.
- **Chosen:**
  - **One question, `GetEverything`** (a): one call gives one consistent picture, and a new table is added in one place. A test lists the tables and fails when there is a new one, until it is returned too.
  - **Nothing is left out because of its status:** removed, ended, voided and cancelled things are there, until the purge deletes them (ADR-43). The details are those of the other questions, so ids of areas, rooms, meters, charge types and invoices still stay inside the service (ADR-41); the history names them by their codes and numbers.
  - **One fixed workbook:** always the same file, sheets and columns, which the app brings up to date; it is not made anew each time.
  - **What can be edited there:** areas, rooms, charge types, prices, meters, readings, people, papers and leases. Invoices, their lines, payments, files and the history are only shown. A row that is gone is offered as a removal, and nothing is removed before the owner confirms.
- **Cost:** the answer holds all the personal data at once and grows with two years of invoices. It stays on the internal network (ADR-48), the app never gives it to the LLM, and an ID number goes into the workbook with its last four digits only (ADR-57). The app must allow replies bigger than gRPC's 4 MB.
- **Not yet:** the workbook itself, in the app.

## ADR-60 — Charges by kind of room

- **Context:** the owner's price list is by area and kind of unit, and the kind also decides how a charge is worked out: in one area rooms and kiosks pay water by head, while a house there pays by its meter. A charge type had one method for the whole area, so the house would have paid water twice.
- **Options:** (a) a room has a kind, and a charge type can be limited to some kinds; (b) a price and a method per kind inside each charge type; (c) the house becomes an area of its own, which changes its code.
- **Chosen:** (a), the same prices as the owner's list with the smallest change.
  - **Kinds** (`RoomKind`): `Room`, `Kiosk`, `House` and `Annex`. A room is a `Room` unless told otherwise; `ChangeRoomKind` changes it, from the next invoice.
  - **`LimitChargeType`** names the kinds that pay a per-room or per-person charge type; none means every kind. An invoice leaves out the types that are not for the room's kind.
  - **Never limited** (rule 332): RENT, which comes from the lease; a metered type, which only the rooms with its meter pay; a manual one, which is added by hand.
  - **Two prices are two types**, each with its own code and the same printed name: WATER by head for rooms and kiosks, WATERM3 by meter for the house.
  - **Stored** as names: `rooms.kind`, and `charge_types.room_kinds` as a list. Rooms made before are `Room`, and charge types made before are for every kind.

## ADR-61 — A meter behind another

- **Context:** a house's electricity meter also counts the annex behind it, which has its own meter and its own bill. The owner's workbook takes the annex's usage off the house's: 623 − 200 = 423 kWh. A room paid its whole meter (ADR-31), so those 200 kWh would have been billed twice.
- **Options:** (a) the service knows which meter is behind which and takes the usage off; (b) the owner adds a credit to the house every month.
- **Chosen:** (a).
  - **`PutMeterBehind`** says that a room's meter is behind another room's, for one charge type; both rooms are in the same area, and it goes one level deep (333). The link is to the room, so it lasts when either meter is replaced.
  - **The main room's bill** is its own usage less the usage of the meters behind over the same days. The charge keeps both as `MeterSegment`s, those taken off marked `Deducted`, so the invoice can show how the number was reached. The room behind is billed as before.
  - **Read on the same day:** the main room's invoice needs a reading of each meter behind on the day its own was read, the move-in day included (325); with another day the difference would be a guess. The next bill starts from the readings this one stopped at, so nothing is taken off twice or left out. A meter put behind later starts at its last reading up to the day the main room's bill starts.
  - **More used behind than on the main meter** is refused (334): one of the readings is wrong.
  - **What a bill used stays:** the last reading of a meter behind, or the meter, cannot be removed while the main room's draft or issued invoice uses it.
  - **Taking the room behind out of use** is refused while its meter is still behind (335): the main room is billed first, or it would pay the usage up to that day.
  - **Taking a meter out from behind** counts from the main room's next invoice, so the main room is billed up to that day first.
  - **`BillArea`** records every reading first and makes the drafts after, so the order of the rooms does not matter.
- **Cost:** making an invoice also loads the rooms behind, and a room behind loads the invoices of its main room.

## ADR-62 — The workbook stays in a folder

- **Context:** the workbook shows the whole database (ADR-59). The owner opens it on their own machine, beside the backups, and does not need the bot to send it.
- **Options:** (a) a folder that the owner and the app share; (b) sent through Telegram both ways, as ADR-57 had it.
- **Chosen:** (a). Telegram never gets the file, and there is always one copy to look at, not a chat full of old ones.
  - **Names in the workbook:** every column the app uses has an English name in the file, such as `rooms.code`, and a hidden sheet holds the owner's word for each fixed choice. The app finds a column by its name, so the owner can move it, and neither the code nor the LLM holds a word of the workbook.
  - **In place:** on the sheets the owner edits, a row is found by its key and changed where it stands, so the owner's own columns stay beside it; one that is gone is emptied. The sheets only to look at (invoices, their lines, payments, files, history) are written again whole. A cell with a formula is never written.
  - **Never over the owner's changes:** a hidden copy keeps what the app wrote last. While a cell the app does not read back yet differs from it, or while the workbook is open in Excel, nothing is written.
  - **Read back:** `/workbook`, or the owner's own words, reads the owner's details, areas, charge types, rooms, own prices, meters, readings, tenants, residents, ID cards, registrations and leases (new ones, and a lease's end day). A cell counts as changed only if it differs both from what the service keeps and from the hidden copy, so a change made through the chat meanwhile is not undone. The bot lists the changes, removals last, under one Save button; Save works only for the latest list and only while the file is as it was, saves in that order and stops at the first refusal, with the service's reason. A row that is gone is removed on the day of the list; a sheet emptied whole removes nothing. Only a meter's last readings can be removed or corrected, and a paper is typed again on a new row rather than changed. A new lease takes its signers in on its signing day (`TakeInTenant`: the deposit and the move-in draft), each meter of the room starting from its latest reading; a latest reading after the signing day is a problem. This is the move-in rule, which the owner turns on in chat once their existing leases are entered, and may turn off again for an old lease they forgot; the bot asks once with a button, and the app's database keeps it beside the owner's id. Until it is on, a new lease is recorded as it is (`SignLease`, no deposit; the residents sheet says who lives there). The owner and the tenant are printed on it from their sheets, else from the tenant's ID card or the latest lease. The id the service gives to a new tenant, paper or lease goes into the row's hidden id. Then the workbook is written again, unless something typed cannot be saved yet (ID details that no ID card or new lease takes): then only the new ids are written, so nothing typed is lost.
  - **A tenant's code** ("K1") exists only in the workbook, beside the tenant's hidden id.
- **Cost:** the file and its copy hold personal data outside the encrypted fields, with ID numbers masked; only the user of the machine can read them. A folder that is synchronised to a cloud takes them there.
- **Not yet:** the service's reasons are in English.

## ADR-63 — Bills in chat

- **Context:** the owner reads the meters on or around each area's collection day, early or late, and wants to send the numbers in chat and see the invoices before they go out. Every change waited for a button (APP-001); for readings that is one button too many, and the periods of ADR-26 are a detail the owner does not want to think about.
- **Options:** (a) the readings saved at once and the drafts shown, one button to issue; (b) the readings read back under a Save button, the drafts shown, then a second button to issue; (c) one button once every room is read.
- **Chosen:** (a).
  - **Saved at once:** readings sent in chat, such as "P1 1315, P2 1042", are checked by code (the room, a meter in use, a whole number) and saved with the drafts they make (`BillArea`, one call per area and month). The bot shows each draft line by line and the rooms still waiting. A charge put on a room's tab, such as a penalty, is saved at once too.
  - **The month:** there is no period to choose. The collection day (the 10th for the owner) only says when the bot asks for the readings; the owner bills on any day, before or after it. A room is billed for the month after its last issued invoice, whatever the day it is read; with none issued yet, for the month it is read in. Each month is issued once; the invoice carries the day it is issued.
  - **Corrections:** a reading sent again for a room that has a draft corrects it: the draft is removed, the meter's last reading is removed if the draft used it, the new one is recorded and the draft is made again; a move-in draft stays one. A charge added to a room with a draft makes the draft again with it.
  - **Issue:** one button under the drafts shown issues exactly those, each with `IssueInvoice`; if one changed or is gone since, nothing is issued and the drafts are shown again. Only the latest button works.
  - **The bot writes first** on an area's collection day, from 8 o'clock: the rooms lived in to read. Once a day; a restart that day may send it again.
- **Cost:** a misread number is saved before the owner sees it; the draft shows it, and the right number sent again corrects it before anything is issued. A correction is several calls: if one is refused, what came before it stays done, and the bot says so.
- **Not yet:** readings from a photo; the service's reasons are in English.

## ADR-78 — A new assistant around the existing Housing service

> The authorized invoice read remains the first integration. ADR-81 changed the business transport to MCP. ADR-90 through ADR-93 replace the earlier runtime, execution and storage design.

- **Context** — The assistant will serve multiple channels while keeping existing Housing capabilities and access to legacy data.
- **Options** — Extend the Telegram app or build a channel-independent application with fresh adapters.
- **Chosen** — Build the application afresh. Preserve the Housing service, its tests and its gRPC contracts. Start with an authorized invoice query using the service's own figures. Keep the old runtime until compatibility and recovery have been demonstrated. This supersedes the Telegram-only application direction in ADR-03 and ADR-56 for the replacement. Deployment topology remains open.
- **Logical architecture approved on 2026-12-17** — Interfaces use controlled ingress and delivery adapters. Shared Application / Orchestration owns deterministic execution, optional supervisor and specialist reasoning, fixed tools, retrieval and bounded RLM. The orchestrator checks authorization, confirmation and budgets. Business services own their workflows and transactions behind gRPC. Typed queries can bypass models entirely.
- **Cost** — Two implementations coexist while old behavior and data compatibility are verified. Only one writer and poller can be active at switchover.

## ADR-79 — Shared assistant execution rules

- **Context** — ADR-78 puts execution under deterministic control. Multiple channels must agree on the meaning of approval, cancellation, partial completion and uncertain service outcomes.
- **Options** — Implement these rules in each adapter, or give the assistant a domain assembly independent of channels and persistence.
- **Chosen** — Model them in `Assistant.Domain` within the shared orchestration layer. The execution task owns step transitions, exact approvals, bounded attempts and the task budget. Current grants must still match the original operation and policy version at dispatch. A disclosure policy controls where a fragment may be used. A schedule produces a stable occurrence key.
- **Scope** — Start with explicit expiry and single-use confirmation for WriteSelf and External. Forbidden operations stay blocked. The new domain enables no Housing writes. ADR-63 continues to describe the existing app. The Owner must settle immediate recording exceptions before enabling those operations in the replacement.
- **Cost** — In-memory checks govern one task instance. The future host must authenticate input, supply trusted current facts and persist decisions, claims, reservations and outcomes atomically. Verify service idempotency, reconciliation after lost replies and restart safety before switching traffic.

## ADR-80 — Assistant context and tool discovery

- **Context** — Several delivery channels and model providers can serve the same owner. Remembered information and visible tool schemas can become stale or reach an unintended audience.
- **Options** — Let each adapter select context and describe tools independently, or share the rules behind provider-independent contracts in the assistant domain.
- **Chosen** — Use `IContextSource` to resolve opaque references for a specific audience and time. `Message` and `MemoryItem` inherit the common checks from `ContextSource`. Bind token estimates to exact revisions. Evaluate tool visibility against a trusted role, channel, input kind, current grant and explicit permission to disclose the schema. ADR-79 still governs dispatch.
- **Scope** — Retain the ADR-58 ceiling for recent messages. In this implementation, each memory revision requires evidence, an explicit expiry and owner confirmation. Keep all content, provider selection, token measurement and persistent storage outside the domain. This change enables no live retention.
- **Cost** — Recheck the revision and disclosure when resolving actual content. The host must invalidate derived data on correction or forgetting and serialize competing updates across processes. A returned reference alone conveys no authority.

## ADR-81 — MCP and generated business contracts

> MCP remains the business transport. ADR-94 removes the shared schemas and generated bindings.

- **Context** — Fixed requests and AI-assisted requests need the same authorized business capabilities. C# and Python consumers need consistent types, precision and field visibility.
- **Options** — Maintain separate gRPC and MCP application routes or use MCP with versioned schemas and generated bindings for fixed consumers.
- **Chosen** — Use MCP for all layer 3 to layer 4 business calls, including direct commands, validated proposals and scheduled work. Keep gRPC and gRPC-Web above that boundary where applicable. Co-hosted delivery can use the application interface. Each service owns its JSON Schemas under `contracts/`. Generate C# and Python models from those schemas. The Housing invoice read replaces the Assistant-local view with one generated contract.
- **Scope** — Supersede the application-to-business transport in ADR-78. Preserve the existing Housing gRPC contract and private command during migration. Discovery grants no authority. Validate service identity, approved schemas, scope, result and recipient. SYS-004 verifies the read contract offline. Live MCP routing and cutover remain separate.
- **Cost** — Both bindings need reproducible generation, drift checks and compatibility tests. Fixed consumers migrate explicitly when a breaking contract changes.

## ADR-90 — Single-user assistant domain

> The single-operator boundary, memory review and recurrence rules remain current.
> ADR-91 retired the standalone app. ADR-92 replaces the execution, scheduled task
> and dispatch rules below, including task ownership and cleanup. A schedule now
> holds an ordered list of tasks. Direct commands bypass scheduling.

- **Context** — One operator can manage assets for several landlords. The replacement assistant needs independent conversations, long-term memory and schedules for each assistant. This replaces the Domain and Application design of ADR-79 and ADR-80 and retires the replacement adapters from ADR-78. Keep ADR-81's shared contracts, the independent Telegram app and Housing intact.
- **Assistants** — Each assistant owns instructions, an explicit allowlist of service-qualified tools, memories and conversations. Use exact tool names. The user, bot and tools can contribute messages. A message is content only and never grants access. Authentication and the user's authority over a particular landlord must be established separately before invoking any service.
- **Memory** — Read the complete memory list before proposing edits. The future application compares meanings, skips duplicates and asks the user to resolve conflicts before applying any edits. Submit the whole reviewed snapshot and its replacement in one operation. Reject stale reviews and duplicate identities or repeated text. A correction preserves the item's identity and creation time. The domain does not authorize a model or external storage to receive raw content.
- **Execution** — Each assistant owns schedules. Each schedule holds a task until it finishes. Immediate commands use `Once` with `StartsAt` set to the current instant. A future one-time command uses the same path with a later start. The application must check current permissions and obtain any required single-use confirmation of the exact action before dispatch. It must handle uncertain outcomes before retrying.
- **Scheduled tasks** — Register at least one approved step. Store the ordered operations, including repetitions, in `Schedule.Task` independently of the input draft. The operation list is fixed. When due, a one-time schedule returns that same task so its steps reflect completion. Only recurring schedules create a fresh task per occurrence, with new task and step IDs and all steps incomplete. The assistant keeps no separate task list.
- **Scheduling** — The first run is at `StartsAt`. The optional `EndsAt` includes the final instant. A late worker may consume one due occurrence at a time while the schedule is active and within the end time. After `EndsAt`, the first due check or start attempt finishes even a paused schedule without dispatching missed work.
- **Schedule status** — `Schedule.Status` starts as `Active`. Deactivation moves an active schedule to `Paused` and activation resumes it. A one-time schedule becomes `Finished` when it hands out its task. A recurring schedule becomes `Finished` when advancing would exceed the end time or supported calendar range. The assistant retains the finished schedule with `Schedule.Task` set to `null`. The caller keeps the returned task and tracks completion on its steps. Deactivation leaves a finished schedule unchanged and activation fails.
- **Recurrence** — Advance from the stored `NextRunAt` by a positive `Interval` (default 1). Hours use elapsed time. Days, weeks, months and years use the schedule's local calendar. Apply .NET `AddMonths` or `AddYears` to the preceding occurrence, so January 31, 2027 advances to February 28 and then March 28. Shift a missing local time forward by the clock gap and use the earlier instant for a repeated time. Store the resulting instant in UTC.
- **Dispatch** — The application must capture the scheduled UTC instant before calling `Assistant.StartScheduledTask`. In one durable operation it must deduplicate by schedule ID and that instant and persist both the new task and the advanced schedule. The domain records work in memory and never invokes a tool.
- **Scope** — This change delivers the in-memory domain. Runtime access, memory review by a model, persistence, scheduling workers and MCP dispatch require a new application. No deployment or switch of traffic is included.

## ADR-91 — Retire the standalone Telegram app

- **Decision** — Remove the standalone bot, its tests, CI job and Compose service. The Assistant solution lives at the repository root. Telegram remains a planned channel. This supersedes the requirement in ADR-78 and ADR-90 to retain the legacy app.
- **Data** — Keep the `telegram` database, its login, initialization and daily backups. Housing and its gRPC API remain independent. Removing the code leaves existing data, workbooks and running deployments untouched.
- **Impact** — This version has no working chat entry point. The legacy bot, workbook commands and chat billing flows described in earlier decisions are historical until a new channel implements them.

## ADR-92 — Task results and agent turns

- **Context** — Commands, scheduled work and model requests can invoke the same operation several times. Each invocation needs an independent result. This decision supersedes schedule ownership, task steps and dispatch in ADR-90. The calendar and memory rules still apply.
- **Execution** — One immutable `ExecutionTask` holds an ID, an operation and a snapshot of its JSON object arguments. Commands build tasks in code and call `TaskRunner.RunAsync` directly. Reject duplicate IDs in a batch before dispatch. A separate request with the same ID goes through all checks again. Only success produces a `ToolResult` with the matching task ID and content.
- **Scheduling** — A standalone `Schedule` snapshots a nonempty, ordered list of tasks. The repository owns the link to an assistant. `TaskRunner.RunDueAsync` supplies the assistant ID, schedule ID and expected UTC instant to the repository. Within one transaction, lock the stored schedule for the assistant, check the expected due instant, apply expiry and call `Schedule.Advance` when due. Commit the updated schedule and any template cleanup before dispatch. A crash after commit can lose an occurrence. There is no separate claims table. A one-time schedule hands out its stored tasks. Recurrences use fresh task IDs. The last handoff or expiry clears the list. A failed dispatch does not reopen an occurrence.
- **Model turns** — `AssistantRunner.RunAsync` creates one `AgentContext` from instructions, memories, the selected conversation and allowed tools. Pass prior blocks separately to `ILlmProvider.GenerateAsync` for this question only. All blocks in one response share a fresh local reply ID. Validate the whole response before dispatch. Each requested task needs a unique ID within the turn. Pair each result or numeric rejection with its `ToolCallBlock` by task ID while preserving block order. Only the runner supplies outcomes. Stop before invoking additional tools on the last permitted model call.
- **Conversation** — Keep intermediate text, approved thinking summaries and tool exchanges local to the turn. A response without calls must contain text. Return and append only final text blocks. Keep provider call identifiers, signatures and opaque replay state in the provider adapter. Scope the mapping to the current turn and discard it on completion or interruption.
- **Assistant errors** — Reset Assistant's rule numbers once for this replacement. Earlier numbers can have different meanings. Interpret historical errors using the emitting version. Keep every other service's numbering unchanged. From this reset onward, retire removed codes permanently. The abstract `AssistantException` enforces the range for each group and carries the original `AssistantError` even when a message adds safe facts. `AgentException` covers configuration, messages and memory (1xx). `ExecutionException` covers tasks and schedules (2xx). `RunnerException` covers coordination (3xx). `InfrastructureException` covers database unavailability (401), MCP failure (411), model unavailability (421) and invalid model configuration (422). Any of these stops the current run.
- **Service errors** — A tool adapter reports a definite business rejection as `ToolException` with the registered service, original code and safe explanation. Codes belong to the issuing service. Commands and schedules propagate the exception and stop the batch. During a model turn, only a `ToolException` from invocation can be converted to the numeric code on the matching tool block. Continue with the remaining calls. Argument mistakes, caller cancellation and unclassified failures retain their .NET types. Adapter timeouts use the corresponding infrastructure code. Never retry an uncertain outcome automatically.
- **Boundaries** — Check the assistant's tool list, current operator scope and service risk before dispatch. Writes and external actions require a single-use confirmation for the exact request. A denied action stops execution. A provider may transmit only approved content. A model suggestion never grants authority.
- **Implementation** — [ADR-93](#adr-93--assistant-storage-and-external-adapters) records how the repositories and adapters implement these rules.

## ADR-93 — Assistant storage and external adapters

**Context** — An assistant needs durable conversations, memory and scheduled work.
The operator can choose different models for different assistants. Commands must
also work without a model. Housing owns invoice data and business rules.

**Storage** — Give Assistant its own PostgreSQL database. Map the
[seven tables](domain-map.md#postgresql) in `AssistantDbContext` with EF Core and
Npgsql. Use `PostgresAssistantRepository` for assistants and context, and
`PostgresScheduleRepository` for schedules and their tasks. Persist explicit
positions for messages, memories and tasks. Serialize conversation appends and
memory replacements per assistant. Check the saved history or reviewed memory
before writing. Each repository operation owns its transaction. The schedule
transaction ends before tool invocation, with the loss window described in ADR-92.

**Model selection** — Store provider and model together as optional shadow
properties on the assistant row. Both can be absent for commands. The host reads
the pair once per text turn through `PostgresAssistantRepository.GetLlmAsync`
and supplies one API key per provider shared across assistants from secrets.
This refines ADR-06. OpenAI, Claude and Gemini implement `ILlmProvider` and share
transport and replay handling in `LlmProvider`. A new wire protocol needs an
adapter and host registration. Provider-specific IDs stay inside Infrastructure.

**Tools** — Apply ADR-81 to commands, model requests and scheduled work.
`McpToolCatalog` checks the registered service, schemas and declared risk.
Only the reviewed Housing invoice read is available (ADR-94 replaces this with a list of approved tools). The host supplies scoped HTTP clients and verifies the operator's
access to the requested data both at authorization and invocation. A write or
external action requires a host callback that consumes a single-use confirmation
for that exact task. Without it the runner stops before invocation.

**Failures** — Default timeouts are 15 seconds per database command, 30 seconds
per MCP request and 120 seconds per model request. Keep caller cancellation
distinct from integration failures. Use the [error groups](domain-map.md#failure-handling)
from ADR-92. A service rejection keeps the issuing service's number.

**Verification and limits** — Tests use temporary PostgreSQL databases and
simulated model and MCP traffic. Presentation, host wiring, a live Housing MCP
endpoint, confirmation UI, scheduled notifications and recovery after interrupted
dispatch remain open. The migration is in source control. It has no deployment
step in the current [Compose stack](operations.md#assistant-deployment-status).

## ADR-94 — The official MCP SDK without shared contracts

- **Context** — The Assistant spoke MCP through its own JSON-RPC code and compared each tool with schemas and generated C# and Python bindings in `contracts/`. Only one tool was covered, nothing used the Python side or the message envelopes, and no MCP server is live yet.
- **Options** — (a) Trust the service for its schemas and results, and keep a list of approved tools with their risk. (b) Use the SDK and keep a hand-written check of each result in Infrastructure.
- **Chosen** — (a). `ModelContextProtocol.Core` handles the handshake, sessions, streaming and paging. `contracts/` is removed and `RiskLevel` moves beside the Application ports. The host approves tools by name and risk in `McpServerOptions`. The service must declare the same risk. Authorization, the single dispatch and the error codes are unchanged. This supersedes the schemas and bindings of ADR-81 and the schema checks of ADR-93.
- **Cost** — A field the service adds by mistake reaches the model, and a changed schema is no longer noticed. Each service answers for what its tools return. Settle the allowed fields before the Housing MCP endpoint goes live.

## ADR-95 — .NET 11

- **Context** — The MCP SDK builds on the version 11 `Microsoft.Extensions` packages. .NET 10 and .NET 11 both leave support on 2028-11-14.
- **Options** — (a) Stay on .NET 10. (b) Move both solutions to .NET 11.
- **Chosen** — (b), with EF Core and Npgsql 11. Reference `Microsoft.EntityFrameworkCore.Relational` directly, because Npgsql asks for an older patch than the other EF Core packages. Python for `market` stays as in ADR-01.
- **Cost** — An Intel or AMD server needs a processor with `x86-64-v2`. EF Core 11 throws `DbQueryConcurrencyException` when data changes in the middle of a split query, where it used to return an empty collection. The caller runs the request again.
