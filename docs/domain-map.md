# Domain map

Diagrams of the Housing service and of the Telegram app that calls it, drawn in Mermaid: GitHub shows them as pictures, and they read as plain text too. They show how the
pieces fit together; the reasons are in [decisions.md](decisions.md), the rules in [requirements.md](requirements.md).

**Keep it in sync:** a change to the model (a class, a relation, a table, a use case flow) updates this map in the same commit.

## 1. Rings

Each project may reference only the rings inside it (ADR-05, ADR-24).

```mermaid
flowchart LR
    Api["Housing.Api<br/>gRPC services (Rpcs/), Wire/,<br/>ErrorInterceptor, migrations at start"] --> Infrastructure
    Infrastructure["Housing.Infrastructure<br/>HousingDbContext, FieldCipher,<br/>Postgres*Repository"] --> Application
    Application["Housing.Application<br/>Ports + workflows (BillingWorkflow,<br/>TenancyWorkflow, RetentionWorkflow, QueryWorkflow)<br/>+ small tasks (RoomService, PersonService,<br/>InvoiceService)"] --> Domain
    Domain["Housing.Domain<br/>Rooms/, People/, Billing/<br/>(references nothing)"]
    App["Telegram app<br/>(section 6)"] -. "gRPC + owner-id header" .-> Api
```

A command goes: the bot calls an RPC with codes ("AT1_P1", "ELEC", an invoice number), never ids (ADR-41) → a service loads only what it needs through its ports → domain methods change the data and
check the rules → the service saves the changes and its audit lines together, once. A small task runs one step; a workflow runs
many, room by room, collects every broken rule and saves nothing if there is one (ADR-42). A question (`QueryWorkflow`) reads
through the same repositories but has no unit of work, so it changes nothing (ADR-45). One of them, `GetEverything`, returns all the
service keeps for the owner, whatever its status, for the workbook (ADR-59).

## 2. Domain classes

Folders: `Rooms/`, `People/`, `Billing/`, each with `Entities/`, `ValueObjects/`, `Enums/` (ADR-29).

```mermaid
classDiagram
    direction LR

    class Area {
        OwnerId
        Code : "AT1", unique among the owner's areas in use
        Name, Address
        CollectionDay, DueDays
        RemovedOn? : taken out of use
        ChangeCode() Rename() Remove(removedOn)
        AddRoom(code, name, kind)
        AddChargeType(code, name, method, unitPrice?, unit?) ChangeTypeCode() LimitChargeType(kinds) RemoveChargeType()
    }
    class Room {
        Code : "P1", written "AT1_P1"; unique among the area's rooms in use
        Name
        Kind : Room | Kiosk | House | Annex
        Prices : own price per PerRoom or Manual type; RENT and DEPOSIT only from the lease
        Tab : the owner's charges waiting
        Cancelled : the owner's charges cancelled before any invoice
        RemovedOn? : taken out of use
        ChangeCode() Rename() ChangeKind() SetPrice() RemovePrice() Remove(removedOn)
        AddMeter() ReplaceMeter() PutMeterBehind(main?) RemoveMeter() RemoveLastReading()
        AddCharge() CancelCharge()
        CreateInvoice(year, month, movedInOn?) RemoveDraft()
    }
    class ChargeType {
        Code : "ELEC"; RENT and DEPOSIT never change
        Name
        Rename() ChangePrice()
        Method : Metered | PerPerson | PerRoom | Manual
        RoomKinds : the kinds of room that pay it; none = every kind
        UnitPrice?
        Unit?
    }
    class Meter {
        ChargeTypeId
        BehindRoomId? : the room whose meter counts this one too
        InstalledOn, RetiredOn?
        Record(readOn, value) ForgetReadingsBefore(day)
    }
    class MeterReading {
        ReadOn
        Value
    }
    class Invoice {
        Year, Month : the period's start
        Status : Draft | Issued | Voided
        MovedInOn? : on a move-in invoice
        Number?, IssuedOn?, DueOn?, Note?
        Issue() Void() Pay(±amount) RemovePayment() WriteNote()
    }
    class Charge {
        ChargeTypeId, Name, Amount, Note?
        StartOn? EndOn? : worked out by the invoice
        AddedOn? : added by the owner
        Quantity?, Unit?, UnitPrice?
        Status : OnTab | Draft | Issued | Cancelled
    }
    class MeterSegment {
        MeterId
        From, To : readings
        Usage = To - From
        Deducted : a meter behind, taken off
    }
    class Payment {
        Amount : negative = paid back
        PaidOn
    }
    class Person {
        <<abstract>>
        LastName, FirstName
        Documents
        AddDocument() RemoveDocument() Rename()
    }
    class Owner {
        SignLease(room, tenants, lease)
        Remove() : no area, no tenant left
    }
    class Tenant {
        RoomId? : where they live now
        MoveIn(room)
        MoveOut(room) : the last one leaves nothing owed
        Remove() : lives nowhere, no lease in force
    }
    class Document {
        <<abstract>>
        Files
        Holders
        AddFile() RemoveFile()
    }
    class IdentityCard
    class ResidenceRegistration
    class ContactDetail {
        Kind : Phone | Email | Zalo | Other
        Value
        Change(value)
    }
    class Lease {
        every field on the paper, rent and deposit included
        RoomId : the room it lets
        EndedOn?, EndReason?
        End(endedOn, reason)
    }
    class LeaseParty {
        LastName, FirstName, IdentityNumber, Phone, Address, BirthDate?
    }
    class DocumentFile {
        ContentType, Size, Sha256
        AddLocation() RemoveLocation()
    }
    class FileLocation {
        Kind : Server | Backup | Cloud
        Path, SavedAt
    }

    Area "1" *-- "*" ChargeType
    Area "1" *-- "*" Room
    Room "1" *-- "*" Meter : one in use per metered type
    Meter "1" *-- "*" MeterReading
    Meter --> ChargeType
    Room "1" *-- "*" Invoice : one per period
    Room "1" o-- "*" Charge : tab
    Invoice "1" *-- "*" Charge
    Invoice "1" *-- "*" Payment
    Charge --> ChargeType
    Charge "1" *-- "*" MeterSegment : metered charges
    Room "1" o-- "*" Tenant : residents
    Person <|-- Owner
    Person <|-- Tenant
    Person "*" -- "*" Document : keeps
    Document <|-- IdentityCard
    Document <|-- ResidenceRegistration
    Document <|-- ContactDetail
    Document <|-- Lease
    Lease --> Room : RoomId
    Lease "1" *-- "2" LeaseParty : owner, tenant
    Document "1" *-- "*" DocumentFile
    DocumentFile "1" *-- "*" FileLocation
```

- A room does not hold its leases: a lease points to its room, and "one lease in force per room" is checked by the Application ring
  and a database index (ADR-32).
- Personal fields (names, contact values, every field of an ID card, a registration and a lease party) are stored encrypted.

## 3. Database tables

PostgreSQL, snake_case, ids made by the domain (ADR-23, ADR-25); codes in capitals (ADR-41). No cascade over business data: a row others depend on cannot be
deleted.

```mermaid
erDiagram
    people ||--o{ areas : "owns (owner_id)"
    people ||--o{ people : "tenant belongs to owner (owner_id)"
    areas ||--o{ rooms : area_id
    areas ||--o{ charge_types : area_id
    rooms ||--o{ meters : room_id
    charge_types ||--o{ meters : charge_type_id
    rooms |o--o{ meters : behind_room_id
    meters ||--o{ meter_readings : meter_id
    rooms ||--o{ people : "residents (room_id)"
    rooms ||--o{ invoices : room_id
    people ||--o{ invoices : "owner_id (unique with number)"
    invoices ||--o{ payments : invoice_id
    invoices ||--o{ charges : invoice_id
    rooms ||--o{ charges : "tab (room_id)"
    charge_types ||--o{ charges : "charge_type_id (no foreign key)"
    people ||--o{ person_documents : person_id
    documents ||--o{ person_documents : document_id
    documents ||--|| identity_cards : id
    documents ||--|| residence_registrations : id
    documents ||--|| contact_details : id
    documents ||--|| leases : id
    rooms ||--o{ leases : "room_id (one with ended_on null)"
    documents ||--o{ document_files : document_id
    document_files ||--o{ file_locations : document_file_id

    areas {
        uuid id
        uuid owner_id
        text code "unique per owner while in use"
        text name
        int collection_day
        int due_days
        date removed_on
    }
    rooms {
        uuid id
        uuid area_id
        text code "unique per area while in use"
        text name
        text kind
        bytea prices "protobuf: price per charge type"
        date removed_on
    }
    charge_types {
        uuid id
        uuid area_id
        text code "unique per area"
        text name
        text method
        text_array room_kinds
        numeric unit_price
        text unit
    }
    charges {
        uuid id
        uuid charge_type_id
        uuid room_id "owner's charges only"
        uuid invoice_id
        numeric amount
        text status
        bytea meter_segments "protobuf"
    }
    people {
        uuid id
        uuid owner_id
        text kind "owner or tenant"
        bytea last_name "encrypted"
        bytea first_name "encrypted"
        uuid room_id
    }
    audit_entries {
        uuid id
        uuid owner_id
        text command
        uuid target_id
        timestamptz at
    }
```

## 4. Flows

The app and its LLM run these flows. Billing an area, taking tenants in, moving out and the monthly purge are workflow calls;
everything else is a small task (ADR-42, ADR-44, "who does what" in the requirements).

### Moving in (one workflow call on the move-in day)

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant Tenancy as TenancyWorkflow

    Owner->>App: "B and C move into AT1_P2 today, 3,000,000, deposit 3,000,000, power 1200, papers 200k" + ID card photos
    App->>Owner: reads the lease and the cards back for confirmation
    Note over App: stores the photos and the lease PDF, encrypted (ADR-49)
    App->>Tenancy: TakeInTenantAsync(AT1_P2, 20/11, [], [B, C with phone and card], lease, [ELEC 1200, PAPERWORK 200000])
    Note right of Tenancy: new tenants and their papers → sign (102, 104; RENT and DEPOSIT take the lease's)<br/>→ readings of the day → the lease's deposit and the amounts on the tab<br/>→ everyone moves in → the move-in draft; any broken rule → nothing saved
    App->>Owner: the draft, for review
    Owner->>App: "issue it"
    App->>Tenancy: (small tasks) IssueInvoiceAsync(AT1_P2, year, month), later PayAsync(number)
```

### Billing an area for a period

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant Billing as BillingWorkflow

    Owner->>App: meter readings (typed or a photo), penalties, repairs
    App->>Owner: reads them back for confirmation
    App->>Billing: BillAreaAsync(AT1, year, month, day, { P1: [ELEC 1950, WATER 230, REPAIR 120000 "new tap"], P2: [...] })
    Note right of Billing: only the rooms given; each needs a lease in force and no invoice for the period.<br/>Any broken rule → WorkflowException with every problem, nothing saved.<br/>Result: every let room's draft (new or earlier), issued invoice, or "no data yet"
    App->>Owner: drafts as an Excel file and a list
    Owner->>App: "issue them"
    App->>Billing: IssueAreaAsync(AT1, year, month, day)
    App->>App: draws each issued invoice as a PNG with no personal data and stores it (ADR-49)
    Note over App,Billing: not built yet: the app sends the PNG's filename and path to Housing (ADR-52)
```

### Moving out (only on the last day of a period, two workflow calls)

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant Tenancy as TenancyWorkflow

    Owner->>App: "AT1_P2 moves out on 4/1, power 1350, 300k off the deposit for a window"
    App->>Tenancy: PrepareMoveOutAsync(AT1_P2, 4/1, [ELEC 1350, REPAIR 300000 "broken window"])
    Note right of Tenancy: refused mid-period (406): rent paid is not given back.<br/>Readings, the lease's deposit back (negative DEPOSIT), the amounts,<br/>then the final draft of the period: new usage and the tab
    App->>Owner: the final draft, such as -2,490,000 (the owner pays back)
    Owner->>App: "done, sent by transfer"
    App->>Tenancy: MoveOutAsync(AT1_P2, 4/1, reason, note)
    Note right of Tenancy: needs the final draft, up to the latest readings (407), the whole deposit given back on it (409), and every earlier invoice paid (408):<br/>issues it, records the settlement for what is left, moves everyone out, ends the lease
```

### Keeping data two years (once a month)

```mermaid
sequenceDiagram
    participant App as Bot app (monthly)
    participant Retention as RetentionWorkflow
    participant Files as File copies

    App->>Retention: PurgeAsync(owner, today)
    Note right of Retention: deletes what was finished before today minus two years:<br/>paid or voided invoices, waived charges, old readings (newest kept),<br/>ended leases, tenants gone, removed rooms and areas, audit lines;<br/>never what is still owed, each invoice on its own (ADR-43, ADR-53)
    Retention-->>App: counts + the path of every copy of each deleted file
    App->>Files: delete every copy (server, backup, cloud)
```

Database backups are kept 30 days, so purged data leaves them within a month.

## 5. How an invoice is made

```mermaid
flowchart TD
    Start["room.CreateInvoice(year, month, movedInOn?)"] --> Waiting{"a draft of another period?"}
    Waiting -- yes --> Refused["refused (330): issue or remove it first"]
    Waiting -- no --> Earlier{"an earlier month voided<br/>and not made again?"}
    Earlier -- "yes, and not a move-in" --> Again["refused (331): make that month again first"]
    Earlier -- no --> Period["period = collection day of the month<br/>to the day before it next month"]
    Period --> Draft{"a draft for this period?"}
    Draft -- yes --> Discard["drop it; the owner's charges<br/>go back on the tab"]
    Draft -- no --> PerRoom
    Discard --> PerRoom["PerRoom and PerPerson types for the room's kind,<br/>not yet billed for the period:<br/>price (room's own or the area's) × quantity × days / period days"]
    PerRoom --> Metered["each meter: from the last billed reading<br/>(or the move-in mark) to the latest reading,<br/>or to the voided invoice's when made again<br/>(the final invoice: always the latest);<br/>less the meters behind it over the same days"]
    Metered --> Tab["every charge waiting on the tab"]
    Tab --> Done["new Draft invoice"]
```

## 6. The Telegram app

One program for every bot (ADR-56), in the same rings. For now it has the Housing bot, which understands the owner's words through the LLM
(ADR-58) and has one command: say whether Housing is up and what the LLM has cost.

```mermaid
flowchart LR
    Bot["TelegramApp.Bot<br/>TelegramSetup, BotWorker,<br/>migrations at start"] --> Infrastructure
    Infrastructure["TelegramApp.Infrastructure<br/>TelegramClient, GrpcHousing,<br/>ClaudeLlmProvider, Postgres*"] --> Application
    Application["TelegramApp.Application<br/>HousingBot, LimitedLlm, Words,<br/>ShortMemory + Ports (ITelegram, IHousing,<br/>ILlmProvider, ...)"]
    Infrastructure -. "asks for messages, sends replies" .-> Telegram["Telegram"]
    Infrastructure -. "gRPC" .-> Housing["Housing.Api"]
    Infrastructure -. "one message" .-> Claude["Claude's API"]
    Infrastructure --> Database[("telegram<br/>handled_updates,<br/>llm_spending, translations")]
```

A message goes:

```mermaid
sequenceDiagram
    participant W as BotWorker
    participant B as HousingBot
    participant T as Telegram
    participant D as handled_updates
    participant L as LimitedLlm
    loop until the app stops
        W->>B: RunOnceAsync
        B->>T: new messages? (waits up to 50 seconds)
        T-->>B: messages
        alt not the owner, or not a private chat
            B->>B: log it, no answer
        else the owner
            B->>D: take the update
            alt taken before
                B->>B: nothing more to do
            else /start, /status, not a text
                B->>T: fixed words
            else the first time, in the owner's words
                B->>L: the message, the short memory, the commands
                L-->>B: words, or a command the code runs, or nothing at the limit
                B->>T: the reply
            end
        end
        Note over W,B: Telegram or the database fails: log it, wait 10 seconds, go on
    end
```

The fixed words go through `Words`, which translates them once. The app's tables:

| Table | Holds |
| --- | --- |
| `handled_updates` | the bot, Telegram's number and when it was taken; kept three days |
| `llm_spending` | what the LLM has cost, one line a month |
| `translations` | the fixed words in each language the owner has written in |

## 7. Shared assistant domain

[ADR-79](decisions.md#adr-79--shared-assistant-execution-rules) describes the shared rules in `apps/assistant/src/Assistant.Domain`. The application uses these rules for the shared read path below. The domain also has its own test suite. The earlier Telegram invoice query still uses its existing read path.

```mermaid
flowchart TD
    Scope["Original action scope"] --> Plan["ExecutionPlan"]
    Limits["AnalysisLimits"] --> Plan
    Plan --> Task["ExecutionTask"]
    Task --> Step["Step progress and dependencies"]
    Action["Current scope and action binding"] --> Task
    Task --> Approval["One exact approval for a write or external action"]
    Task --> Budget["Shared execution budget"]
    Step --> Attempt["Attempt with stable operation identity"]
    Attempt --> Outcome{"Outcome"}
    Outcome -->|Verified success| Release["Release dependent steps"]
    Outcome -->|Known safe to retry| Retry["Check deadline, limits and fresh authority"]
    Outcome -->|Uncertain| Reconcile["Reconcile before new work"]
    Outcome -->|Failed| Stop["Cancel pending work and keep verified effects"]
```

- **Plans** may contain independent steps. A running bounded analysis may add a read-only child within the task scope, depth and step limits. New steps depend on their parent. Expansion increments the plan version and invalidates outstanding approvals.
- **Dispatch** checks current authority, prerequisites, time, concurrency, approval and the available reservation under one task lock. A failed reservation leaves the approval usable until expiry. Attempts share the task and step identity across retries. Actual usage settles a reservation once after the attempt stops. An unresolved charge keeps its full reservation.
- **Recovery** retains verified step outcomes when cancellation or failure interrupts a plan. Inspect a step to read its latest attempt and retry time. Reconcile an ambiguous result against authoritative evidence. Retry only after a verified absence of effects. A write retry needs a fresh approval.
- **Scheduling and disclosure** are independent rules. Schedule ID and intended UTC instant identify an occurrence. The original time zone stays with the schedule. An occurrence grants no authority. Each context fragment has explicit allowed combinations of owner, role, recipient and purpose.
- **Integration still required** includes authenticating the owner, loading registered policies, canonicalizing action references, providing trusted time and enforcing a durable unique occurrence key. Test simultaneous workers, recovery after dispatch, atomic consumption of approvals and budget, provider settlement and service-side deduplication when storage and execution adapters exist.

### Conversation, memory and tool discovery

[ADR-80](decisions.md#adr-80--assistant-context-and-tool-discovery) covers the inputs to a single assistant call. The host supplies trusted identities, current time, source objects, estimates and registrations. The domain holds opaque references to approved projections.

| Model | Rule |
| --- | --- |
| `Conversation` and `Message` | Keep up to 20 turns for at most 24 hours per owner and conversation. Reject out-of-order deliveries and duplicates in the active window. Eviction and closure invalidate held messages. |
| `MemoryItem` | Propose a preference, decision or project note with provenance. Confirm the exact revision before recall. Correction replaces the revision and returns it to proposed. Forgetting ends recall permanently for that instance. |
| `IContextSource` and `ContextSource` | Resolve references only within the validity interval and for an explicitly allowed owner, role, recipient and purpose. Expiry is exclusive. |
| `ContextBudget` | Reserve output and safety space within total capacity, apply the input limit and subtract fixed input. Recheck each measured revision. Require all essentials to fit, then take optional items in caller priority order. |
| `AgentRole`, `Capability` and `ToolPolicy` | Match the exact operation, version, risk, channel and input kind. Require a current owner grant and schema disclosure. Dispatch still checks current authority and approval. |

Locks protect mutations on a single object. The application must revalidate snapshots before use, coordinate across workers and remove stale content from stores and caches. No model, channel or storage adapter is wired to these rules yet.

## 8. Shared assistant reads

[Assistant.Application](../apps/assistant/src/Assistant.Application/UseCases) exposes typed use cases under [ADR-82](decisions.md#adr-82--application-use-cases-for-assistant-reads). The host supplies an authenticated `RequestContext` separately. The caller cannot grant access through message content.

```mermaid
flowchart TD
    A["GetInvoice.Query"] --> B["GetInvoice"]
    C["IncomingMessage.Text"] --> D["ProcessMessage"]
    D --> E["Orchestrator"]
    E -->|Validated invoice proposal| B
    B --> F["ToolExecutor"]
    F --> G["IToolProvider"]
    G --> H["ResponseComposer and final access check"]
    H --> I["OutgoingMessage"]
```

1. [UseCase](../apps/assistant/src/Assistant.Application/UseCases/UseCase.cs) checks the event, conversation and deadline, links cancellation and resolves current access for either input. [AssistantEndpoint](../apps/assistant/src/Assistant.Application/Execution/AssistantEndpoint.cs) keeps the existing `IAssistant` contract for command and text envelopes.
2. [GetInvoice](../apps/assistant/src/Assistant.Application/UseCases/Housing/GetInvoice.cs) binds a direct query to `invoice.get` v1. It needs the invoice number and event metadata. No agent or context builder is required.
3. [ProcessMessage](../apps/assistant/src/Assistant.Application/UseCases/Conversations/ProcessMessage.cs) uses the orchestrator to select authorized context and coordinate the supervisor and at most one specialist. Each agent rechecks access and time before reservation and inference. Unknown usage stays reserved for reconciliation. A proposed number must be unambiguous in both the original message and the text presented to the agent.
4. An approved invoice proposal continues inside the same request through `GetInvoice`. It retains the proposing role, model audience, evidence revisions and remaining capacity. Both paths use `ToolRegistry` to match the registered service and schemas. `ToolExecutor` rechecks access, executes one bound attempt and verifies the recipient before disclosure. `ResponseComposer` checks the receipt and registered payload validator. Failure details require explicit permission.

Housing owns the [v1 schemas and generated C# and Python bindings](../contracts/README.md). The [offline MCP provider](../apps/assistant/tests/Assistant.Tests/Application/InvoiceToolProvider.cs) checks the service and both schemas from `tools/list` against local registration and repeats the check at invocation. Only the number in `GetInvoiceRequest` travels in `tools/call` arguments. The provider accepts a matching invoice from successful `structuredContent` only. Both routes return `OutgoingMessage.Data<Invoice>` with the number, year, month, status, total, paid, balance and optional issue and due dates.

The private Telegram `/invoice` command still calls `ReadInvoice` through `IInvoiceReader`. `GrpcInvoiceReader` maps the existing Housing v1 reply into the same generated `Housing.Contracts.V1.Invoice` inside `InvoiceResult.Found`. The shared route never retries through this private path.

[ADR-81](decisions.md#adr-81--mcp-and-generated-business-contracts) sets the business protocol. Live routing still needs authenticated service ingress, an MCP adapter, durable deduplication, atomic usage accounting, recovery and service-side idempotency. The shared read performs no writes or external sends.
