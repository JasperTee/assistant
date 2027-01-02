# Domain map

Sections 1–5 cover Housing. For Assistant, see the [domain](#6-single-user-assistant-domain),
[application](#7-assistant-application), [infrastructure](#8-assistant-infrastructure)
and [Presentation handoff](#9-presentation-handoff). See [decisions.md](decisions.md)
for the rationale and [requirements.md](requirements.md) for product scope.

**Keep it in sync:** a change to the model (a class, a relation, a table, a use case flow) updates this map in the same commit.

## 1. Rings

Each project may reference only the rings inside it (ADR-05, ADR-24).

```mermaid
flowchart LR
    Api["Housing.Api<br/>gRPC services (Rpcs/), Wire/,<br/>ErrorInterceptor, migrations at start"] --> Infrastructure
    Infrastructure["Housing.Infrastructure<br/>HousingDbContext, FieldCipher,<br/>Postgres*Repository"] --> Application
    Application["Housing.Application<br/>Ports + workflows (BillingWorkflow,<br/>TenancyWorkflow, RetentionWorkflow, QueryWorkflow)<br/>+ small tasks (RoomService, PersonService,<br/>InvoiceService)"] --> Domain
    Domain["Housing.Domain<br/>Rooms/, People/, Billing/<br/>(references nothing)"]
```

A Housing client calls an RPC with codes ("AT1_P1", "ELEC", an invoice number), never ids (ADR-41) → a service loads only what it needs through its ports → domain methods change the data and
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

These diagrams show the intended client interactions with the implemented Housing workflows. The new Assistant has no live client yet. Billing an area, taking tenants in, moving out and the monthly purge are workflow calls;
everything else is a small task (ADR-42, ADR-44, "who does what" in the requirements).

### Moving in (one workflow call on the move-in day)

```mermaid
sequenceDiagram
    actor Owner
    participant App as Future Assistant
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
    participant App as Future Assistant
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
    participant App as Future Assistant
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
    participant App as Future Assistant (monthly)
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

## 6. Single-user Assistant domain

[ADR-90](decisions.md#adr-90--single-user-assistant-domain) describes the
[in-memory domain](../src/Assistant.Domain). [ADR-92](decisions.md#adr-92--task-results-and-agent-turns) updates task execution. One operator can
manage properties for multiple landlords. Housing keeps its owner IDs.

```mermaid
classDiagram
    Assistant "1" *-- "0..*" Conversation : Conversations
    Conversation "1" *-- "0..*" Message : Messages
    Message --> MessageActor : Actor
    Assistant "1" *-- "0..*" MemoryItem : Memories
    AgentContext --> Message : Selected history
    AgentContext --> MemoryItem : Memories
    AgentReply <|-- TextBlock
    AgentReply <|-- ThinkingBlock
    AgentReply <|-- ToolCallBlock
    ToolCallBlock --> ExecutionTask : Task
    ToolCallBlock --> "0..1" ToolResult : Result
    Schedule "1" *-- "0..*" ExecutionTask : Tasks
    Schedule --> ScheduleFrequency : Frequency
    Schedule --> ScheduleStatus : Status
    class ExecutionTask {
        Guid Id
        string Operation
        JsonElement Arguments
    }
```

| Operation | Effect |
| --- | --- |
| `Assistant.CanUse` | Match a tool name exactly against the assistant's own list. The host approves the [risk level](../src/Assistant.Application/Ports/RiskLevel.cs) of each tool and its service declares the same one. |
| `Assistant.AddConversation` and `Conversation.Append` | Keep conversations separate. Append nonblank user, bot or tool messages in chronological order. Equal timestamps preserve insertion order. |
| `Assistant.ApplyMemories` | Replace the complete reviewed list atomically on this instance. Reject a stale review, duplicate IDs and repeated text. `MemoryItem.Revise` preserves the ID and creation time. |
| `ExecutionTask` | Describe one invocation with immutable inputs. Creating two tasks with identical operations and arguments still gives them distinct IDs. |
| `Schedule` | Store an independent, read-only list of approved tasks with immutable argument snapshots. Preserve the order and repeated operations. |
| `Schedule.Deactivate` and `Schedule.Activate` | Pause an active schedule or resume a paused one. A finished schedule cannot resume. |
| `Schedule.IsDue` | A run exactly at `EndsAt` is allowed. A check after that instant finishes the schedule and clears its tasks, even if paused. |
| `Schedule.Advance` | Consume one occurrence. A one-time schedule hands out its stored tasks. Recurring schedules create tasks with new IDs and the same arguments. The last handoff clears the list. |

A daily schedule with interval 7 starting January 13, 2027 and ending January 31
runs on January 13, 20 and 27. On January 27 the caller receives the last batch.
The finished schedule has an empty task list. A monthly
schedule starting January 31 advances to February 28, then March 28.

## 7. Assistant application

The [application](../src/Assistant.Application) has two entry points for
immediate work. A future worker can also use the task runner. The button,
chat and worker below represent callers that still need to be built.

```mermaid
flowchart TD
    Command["Button or command"] -->|"ExecutionTask list"| Runner["TaskRunner.RunAsync"]
    Runner -->|"ToolResult list by TaskId"| Command
    Chat["Text message"] --> Turn["AssistantRunner.RunAsync"]
    Turn -->|"AgentContext and prior blocks for this question"| Model["ILlmProvider"]
    Model -->|"Ordered AgentReply blocks"| Turn
    Turn -->|"Requested tasks"| Runner
    Runner -->|"Results and business error codes by TaskId"| Turn
    Turn -->|"Final text blocks"| Chat
    Worker["Scheduled worker"] --> Due["TaskRunner.RunDueAsync"]
    Due -->|"Assistant ID, schedule ID and due instant"| Store["IScheduleRepository.TakeDueTasksAsync"]
    Store -->|"Tasks for this occurrence"| Due
    Due --> Runner
    Runner -->|"ToolResult list"| Due
    Due -->|"Occurrence results"| Worker
    Runner -->|"Check scope and risk, then invoke"| Client["IToolClient"]
    Client -->|"One ToolResult per invocation"| Runner
```

- **Command**. The caller defines the ordered operations and arguments. The runner checks permissions and returns results in request order. A tool failure stops the batch and propagates to the caller.
- **AssistantRunner**. Take a snapshot of the instructions, memories, selected conversation including the question, and permitted tools. Send this context and the current question's prior blocks separately. Each model response shares one local reply ID. Keep intermediate text, approved summaries and tool exchanges in order. Pair outcomes by task ID. Only final text goes back to the user and into conversation history. Each provider adapter owns provider-specific identifiers and replay state.
- **Scheduled work**. The repository checks access to the stored schedule before checking expiry or claiming work. It locks the schedule row and commits the advanced state before dispatch. A crash after commit can lose the occurrence. Notification routing belongs to the future host.

A batch requires distinct task IDs. A model turn also rejects reused task IDs
across its replies. A new request must pass authorization and confirmation again.

### Failure handling

The four groups inherit from `AssistantException`. Each group validates its
own range. The exception carries an `AssistantError` with a code and an English
explanation. A more specific message can add facts while preserving the rule.
The following table maps the previous Assistant design to the one-time reset in
[ADR-92](decisions.md#adr-92--task-results-and-agent-turns).

| Exception | Current | Previous | Rule |
| --- | --- | --- | --- |
| AgentException | 101 | 501 | InvalidAssistant |
| AgentException | 102 | 502 | InvalidTool |
| AgentException | 111 | 403 | InvalidMessage |
| AgentException | 121 | 405 | InvalidMemory |
| AgentException | 122 | 503 | DuplicateMemory |
| AgentException | 123 | 504 | MemoriesChanged |
| ExecutionException | 201 | 601 | InvalidOperationName |
| ExecutionException | 202 | 602 | InvalidArguments |
| ExecutionException | 211 | 701 | InvalidSchedule |
| ExecutionException | 212 | 702 | ScheduleNotDue |
| ExecutionException | 213 | 703 | ScheduleFinished |
| ExecutionException | 214 | 704 | InvalidInterval |
| ExecutionException | 215 | 705 | InvalidScheduleRange |
| RunnerException | 301 | 801 | InvalidReply |
| RunnerException | 302 | 802 | RoundLimit |
| RunnerException | 303 | 807 | ConversationDenied |
| RunnerException | 311 | 803 | ToolDenied |
| RunnerException | 312 | 804 | ConfirmationRequired |
| RunnerException | 313 | 805 | InvalidToolResult |
| RunnerException | 314 | 806 | ScheduleDenied |
| InfrastructureException | 401 | — | DatabaseUnavailable |
| InfrastructureException | 411 | — | McpUnavailable |
| InfrastructureException | 421 | — | LlmUnavailable |
| InfrastructureException | 422 | — | InvalidLlmConfiguration |

All local rules stop the run. A definite rejection from an external service
uses a separate `ToolException` with the service name, original code and safe
explanation. Commands and scheduled work propagate it. During a model turn,
`TaskRunner` handles this exception only at invocation. It passes the numeric
code to the matching `ToolCallBlock` and continues with the remaining tasks.
For example, Housing code 311 means a duplicate charge type. Assistant code
311 means the tool was denied and stops the run. The exception type identifies
the source even when the numbers match.

Argument errors, caller cancellation and unexpected failures keep their .NET types.
Known adapter failures stop the run with a safe infrastructure code. Uncertain outcomes stop dispatch. There is no automatic retry or rollback
of earlier tool calls.

The standalone Telegram app was retired in [ADR-91](decisions.md#adr-91--retire-the-standalone-telegram-app).

## 8. Assistant infrastructure

[Assistant.Infrastructure](../src/Assistant.Infrastructure) implements the
[application ports](../src/Assistant.Application/Ports) as described in
[ADR-93](decisions.md#adr-93--assistant-storage-and-external-adapters).

| Application port | Implementation | Consumer |
| --- | --- | --- |
| `IAssistantRepository` | `PostgresAssistantRepository` | Future host loads an assistant and explicitly saves the conversation |
| `IScheduleRepository` | `PostgresScheduleRepository` | Worker lists due schedules, then `TaskRunner` takes one occurrence |
| `IToolClient` | `McpToolClient` with `McpToolCatalog` | `TaskRunner` authorizes and invokes each task |
| `ILlmProvider` | `OpenAiLlmProvider`, `ClaudeLlmProvider`, `GeminiLlmProvider` | `AssistantRunner` calls the selected adapter for the turn |

### PostgreSQL

`AssistantDbContext` uses Npgsql, EF Core and the initial migration. Each repository
operation uses its own transaction. Use a dedicated context per concurrent worker.
The default database command timeout is 15 seconds.

| Table | Stored information |
| --- | --- |
| assistants | ID, name, instructions, optional provider and model together as EF shadow properties |
| assistant_tools | Assistant ID and permitted operation as a composite key |
| memories | ID, assistant ID, content, position and creation instant |
| conversations | ID and assistant ID |
| messages | ID, conversation ID, actor, content, position and creation instant |
| schedules | ID, assistant ID, frequency, interval, starts, optional end, next run, time zone and status |
| execution_tasks | ID, schedule ID, position, operation and JSONB arguments |

`PostgresAssistantRepository` restores IDs and explicit list order. Conversation
saves append only to a matching history. Memory changes lock the assistant row,
check the reviewed list and apply all changes atomically. The caller still needs
to review semantic duplicates and resolve conflicting facts before replacement.
Provider selection is available through `ConfigureLlmAsync` and `GetLlmAsync` on
the concrete repository. A command-only assistant can leave both fields empty.

`PostgresScheduleRepository` returns due and expired schedules for an assistant.
The worker supplies the expected UTC instant. A row lock and comparison at
PostgreSQL microsecond precision prevent a concurrent worker from taking that
occurrence twice. The final dispatch or expiry removes the stored tasks.
Pausing and resuming preserve the current next run. There is no dispatch log,
automatic retry or recovery of work between commit and invocation.

### MCP and model adapters

The host supplies a scoped authenticated HTTP client per trusted server with
redirects disabled. It must establish the current operator and authorized
landlord independently of tool arguments. `McpServerOptions` names the server
and lists its approved tools with their risk, such as `invoice.get` as `Read`.
`McpToolCatalog` connects with the official SDK, which negotiates the protocol
version, and publishes an approved tool as `housing.invoice.get` when its
`_meta.riskLevel` matches. The input schema comes from the server.
`RefreshAsync` replaces the catalog after a successful discovery and reconnects
ended sessions. Dispose the catalog to close them.

`McpToolClient` rejects repeated argument keys and checks host authorization
before dispatch, then passes `structuredContent` on as it is. A definite
rejection uses `isError: true` and a positive integer `_meta.errorCode`. Raw
error text stays out of the model. Connecting, discovery and each call have
30 seconds by default.

The host selects OpenAI Responses, Claude Messages or Gemini generateContent once
per question. Use one secret per provider outside PostgreSQL. Supply dedicated
HTTP clients with redirects disabled and a client timeout long enough for
the per-request limit (120 seconds by default). Caller cancellation propagates.
Adapters expose only approved tools listed for that assistant and keep native
call IDs and opaque replay data associated with that turn's tasks. Intermediate
tool calls and results stay out of conversation history. The host must enforce
the [disclosure rules](security.md) before persisting content or sending it to
any provider. Only approved user and bot messages enter provider history.

The tests use isolated PostgreSQL containers and simulated HTTP exchanges.
There is no production host, live Housing MCP endpoint or confirmation UI.
Without a trusted confirmation callback, writes and external actions are denied.

## 9. Presentation handoff

[PR #70](https://github.com/JasperTee/assistant/pull/70) added the runners and
[PR #71](https://github.com/JasperTee/assistant/pull/71) added the adapters.
The next design task is the channel boundary. The following examples use the
existing runners. The first channel, project layout and message mapping remain open.

### One invoice, two inputs

Authenticate the operator, resolve the selected assistant and authorized
landlord, and validate the requested lookup in that scope. Load the assistant
with `IAssistantRepository.GetAsync`. Supply the scoped MCP client to the runner.

| Input | Call | What the caller receives |
| --- | --- | --- |
| Button for invoice A01 | Build an `ExecutionTask` for `housing.invoice.get` with `{"number":"A01"}` in code. Call [TaskRunner.RunAsync](../src/Assistant.Application/TaskRunner.cs) with the ordered task list. | Match each `ToolResult` by `TaskId` and render the validated invoice. This path needs neither a schedule nor an LLM. |
| Text asking for invoice A01 | Choose the configured provider and model. Pass the selected conversation and approved text to [AssistantRunner.RunAsync](../src/Assistant.Application/AssistantRunner.cs). The model can request the same task. | The model receives the approved result or a business error code. The caller receives only final text blocks in order. |

For text, select the **same conversation instance** from `assistant.Conversations`
or use `assistant.AddConversation()`. A separate `GetConversationAsync` returns
another instance and the runner rejects it with code 303. The runner appends the
question in memory before the first model call. On success it appends final bot
text. The caller checks [disclosure rules](security.md#sensitive-data) and calls
`SaveConversationAsync(assistant.Id, conversation, cancellationToken)` explicitly.
An interrupted turn can leave an unanswered question in memory.

Scheduled work has its own caller. A worker can list due schedules with
`GetDueSchedulesAsync` and call `TaskRunner.RunDueAsync` for each. The worker
must decide where authorized results go. Neither runner sends a channel message.

### Decisions for the next session

- Choose the first channel and how its authenticated events select the assistant,
  conversation and landlord. Define its message types with the channel.
- Define how the channel renders results and safe errors, handles duplicate
  events and interrupted turns, and limits what enters storage or a model.
  `TaskRunner` checks duplicate task IDs within a batch and `AssistantRunner`
  checks across replies in a turn. A new channel event starts a separate request.
- Plan the host wiring for repositories, HTTP clients and authorization callbacks.
  Resolve the chosen model adapter using .NET keyed services in the future
  host's `Program.cs`. Keep live Housing MCP connectivity and
  [deployment](operations.md#assistant-deployment-status) explicit dependencies.

Start with [TaskRunnerTests](../tests/Assistant.Application.Tests/TaskRunnerTests.cs)
for direct commands and
`RunAsync_StoredAssistant_RoutesOpenAiToolCallAndPersistsOnlyFinalReply` in
[PostgresAssistantRepositoryTests](../tests/Assistant.Infrastructure.Tests/PostgresAssistantRepositoryTests.cs)
for a stored conversation with simulated HTTP. The latter uses a test authorization
callback. A live host must also verify the operator and landlord.
