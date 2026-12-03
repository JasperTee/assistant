# Domain map

Diagrams of the Housing service, drawn in Mermaid: GitHub shows them as pictures, and they read as plain text too. They show how the
pieces fit together; the reasons are in [decisions.md](decisions.md), the rules in [requirements.md](requirements.md).

**Keep it in sync:** a change to the model (a class, a relation, a table, a use case flow) updates this map in the same commit.

## 1. Rings

Each project may reference only the rings inside it (ADR-05, ADR-24).

```mermaid
flowchart LR
    Api["Housing.Api<br/>gRPC entry point (next)"] --> Infrastructure
    Infrastructure["Housing.Infrastructure<br/>HousingDbContext, FieldCipher,<br/>Postgres*Repository"] --> Application
    Application["Housing.Application<br/>Ports + workflows (BillingWorkflow)<br/>+ small tasks (RoomService, PersonService,<br/>InvoiceService)"] --> Domain
    Domain["Housing.Domain<br/>Rooms/, People/, Billing/<br/>(references nothing)"]
    Bot["Telegram bot app (later)"] -. gRPC .-> Api
```

A command goes: the bot calls an RPC with codes ("AT1_P1", "ELEC", an invoice number), never ids (ADR-41) → a service loads only what it needs through its ports → domain methods change the data and
check the rules → the service saves the changes and its audit lines together, once. A small task runs one step; a workflow runs
many, room by room, collects every broken rule and saves nothing if there is one (ADR-42).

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
        AddRoom(code, name)
        AddChargeType(code, name, method, unitPrice?, unit?) ChangeTypeCode() RemoveChargeType()
    }
    class Room {
        Code : "P1", written "AT1_P1"; unique among the area's rooms in use
        Name
        Prices : own price per PerRoom or Manual type; RENT and DEPOSIT only from the lease
        Tab : the owner's charges waiting
        RemovedOn? : taken out of use
        ChangeCode() Rename() SetPrice() RemovePrice() Remove(removedOn)
        AddMeter() ReplaceMeter() RemoveMeter() RemoveLastReading()
        AddCharge() CancelCharge()
        CreateInvoice(year, month, movedInOn?) RemoveDraft()
    }
    class ChargeType {
        Code : "ELEC"; RENT and DEPOSIT never change
        Name
        Rename() ChangePrice()
        Method : Metered | PerPerson | PerRoom | Manual
        UnitPrice?
        Unit?
    }
    class Meter {
        ChargeTypeId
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
        MoveIn(room) MoveOut(room)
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
    meters ||--o{ meter_readings : meter_id
    rooms ||--o{ people : "residents (room_id)"
    rooms ||--o{ invoices : room_id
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
        bytea prices "protobuf: price per charge type"
        date removed_on
    }
    charge_types {
        uuid id
        uuid area_id
        text code "unique per area"
        text name
        text method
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

The app and its LLM run these flows. Billing an area is one workflow call; the others are still small tasks in order, until their
workflows come (ADR-42, "who does what" in the requirements).

### Moving in

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant People as PersonService
    participant Rooms as RoomService
    participant Billing as InvoiceService

    Owner->>App: "B moves into AT1_P2 today, deposit 3,000,000"
    App->>People: AddTenantAsync, AddDocumentAsync (phone, and the ID card read from a photo)
    App->>Rooms: SignLeaseAsync(AT1_P2, [tenant], lease)
    Note right of Rooms: refused if the room has a lease in force (102)
    App->>Billing: RecordReadingAsync(AT1_P2, ELEC / WATER, move-in day)
    Note right of Rooms: the room's prices for RENT and DEPOSIT become the lease's (ADR-41)
    App->>Rooms: AddChargeAsync(AT1_P2, DEPOSIT, no amount: the lease's deposit), AddChargeAsync(AT1_P2, PAPERWORK)
    App->>Rooms: MoveInAsync(tenant, AT1_P2)
    App->>Billing: CreateInvoiceAsync(AT1_P2, year, month, movedInOn)
    Note right of Billing: rent and per-person charges from the move-in day,<br/>0-usage meter marks, deposit, paperwork
    App->>Owner: the draft, for review
    Owner->>App: "issue it"
    App->>Billing: IssueInvoiceAsync(AT1_P2, year, month), later PayAsync(number)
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
```

### Moving out (at the end of a period)

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant Rooms as RoomService
    participant Billing as InvoiceService

    Owner->>App: "AT1_P2 moves out on the 4th"
    App->>Billing: RecordReadingAsync(AT1_P2, each metered type, last day)
    App->>Rooms: AddChargeAsync(AT1_P2, DEPOSIT, minus the room's deposit from the lease)
    App->>Billing: CreateInvoiceAsync(AT1_P2, same period)
    Note right of Billing: only new usage and the tab: the period's<br/>rent and charges are already billed
    App->>Billing: IssueInvoiceAsync(AT1_P2, period), PayAsync(number, negative = paid back), WriteNoteAsync(number)
    App->>Rooms: MoveOutAsync(tenant), EndLeaseAsync(lease, last day, reason)
```

### Keeping data two years (once a month)

```mermaid
sequenceDiagram
    participant App as Bot app (monthly)
    participant Retention as RetentionWorkflow
    participant Files as File copies

    App->>Retention: PurgeAsync(owner, today)
    Note right of Retention: deletes what was finished before today minus two years:<br/>paid or voided invoices, waived charges, old readings (newest kept),<br/>ended leases, tenants gone, removed rooms and areas, audit lines;<br/>never what is still owed (ADR-43)
    Retention-->>App: counts + the path of every copy of each deleted file
    App->>Files: delete every copy (server, backup, cloud)
```

Database backups are kept 30 days, so purged data leaves them within a month.

## 5. How an invoice is made

```mermaid
flowchart TD
    Start["room.CreateInvoice(year, month, movedInOn?)"] --> Period["period = collection day of the month<br/>to the day before it next month"]
    Period --> Draft{"a draft for this period?"}
    Draft -- yes --> Discard["drop it; the owner's charges<br/>go back on the tab"]
    Draft -- no --> PerRoom
    Discard --> PerRoom["PerRoom and PerPerson types not yet billed for the period:<br/>price (room's own or the area's) × quantity × days / period days"]
    PerRoom --> Metered["each meter: from the last billed reading<br/>(or the move-in mark) to the latest reading"]
    Metered --> Tab["every charge waiting on the tab"]
    Tab --> Done["new Draft invoice"]
```
