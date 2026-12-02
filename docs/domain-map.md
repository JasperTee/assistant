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
    Application["Housing.Application<br/>Ports + RoomService, PersonService,<br/>InvoiceService"] --> Domain
    Domain["Housing.Domain<br/>Rooms/, People/, Billing/<br/>(references nothing)"]
    Bot["Telegram bot app (later)"] -. gRPC .-> Api
```

A command goes: the bot calls an RPC → a service loads only what it needs through its ports → one domain method changes the data and
checks the rules → the service saves the changes and one audit line together.

## 2. Domain classes

Folders: `Rooms/`, `People/`, `Billing/`, each with `Entities/`, `ValueObjects/`, `Enums/` (ADR-29).

```mermaid
classDiagram
    direction LR

    class Area {
        OwnerId
        Name, Address
        CollectionDay, DueDays
        RemovedOn? : taken out of use
        AddRoom(name) Remove(removedOn)
        AddChargeType(name, method, unitPrice?, unit?) RemoveChargeType()
    }
    class Room {
        Name
        Prices : own price per PerRoom or Manual type; signing sets rent and deposit
        Tab : the owner's charges waiting
        RemovedOn? : taken out of use
        SetPrice() RemovePrice() Remove(removedOn)
        AddMeter() ReplaceMeter() RemoveMeter() RemoveLastReading()
        AddCharge() CancelCharge()
        CreateInvoice(year, month, movedInOn?) RemoveDraft()
    }
    class ChargeType {
        Name
        Method : Metered | PerPerson | PerRoom | Manual
        UnitPrice?
        Unit?
    }
    class Meter {
        ChargeTypeId
        InstalledOn, RetiredOn?
        Record(readOn, value)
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
        SignLease(room, tenants, lease, rentTypeId, depositTypeId)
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

PostgreSQL, snake_case, ids made by the domain (ADR-23, ADR-25). No cascade over business data: a row others depend on cannot be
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
        citext name
        int collection_day
        int due_days
        date removed_on
    }
    rooms {
        uuid id
        uuid area_id
        citext name
        bytea prices "protobuf: price per charge type"
        date removed_on
    }
    charge_types {
        uuid id
        uuid area_id
        citext name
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

The app and its LLM run these flows, one service call at a time; the services never loop or choose (ADR-18, "who does what" in
the requirements).

### Moving in

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant People as PersonService
    participant Rooms as RoomService
    participant Billing as InvoiceService

    Owner->>App: "B moves into room 2 today, deposit 3,000,000"
    App->>People: AddTenantAsync, AddDocumentAsync (phone, and the ID card read from a photo)
    App->>Rooms: SignLeaseAsync(room, [tenant], lease, Rent, Deposit)
    Note right of Rooms: refused if the room has a lease in force (102)
    App->>Billing: RecordReadingAsync(each meter of the room, move-in day)
    Note right of Rooms: the room's prices for the Rent and Deposit types become the lease's (ADR-38)
    App->>Rooms: AddChargeAsync(Deposit, no amount: the lease's deposit), AddChargeAsync(Paperwork)
    App->>Rooms: MoveInAsync(tenant, room)
    App->>Billing: CreateInvoiceAsync(room, year, month, movedInOn)
    Note right of Billing: rent and per-person charges from the move-in day,<br/>0-usage meter marks, deposit, paperwork
    App->>Owner: the draft, for review
    Owner->>App: "issue it"
    App->>Billing: IssueInvoiceAsync, later PayAsync
```

### Billing every room for a period

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant Billing as InvoiceService

    Owner->>App: meter readings (typed or a photo)
    App->>Owner: reads them back for confirmation
    loop each meter
        App->>Billing: RecordReadingAsync(meter, day, value)
    end
    loop each let room
        App->>Billing: CreateInvoiceAsync(room, year, month)
    end
    Note right of Billing: per-room and per-person charges for the period ahead,<br/>usage since the last billed reading, everything on the tab
    App->>Owner: drafts as an Excel file and a list
    Owner->>App: "issue them"
    loop each draft
        App->>Billing: IssueInvoiceAsync(invoice, day)
    end
```

### Moving out (at the end of a period)

```mermaid
sequenceDiagram
    actor Owner
    participant App as Bot app + LLM
    participant Rooms as RoomService
    participant Billing as InvoiceService

    Owner->>App: "Room 2 moves out on the 4th"
    App->>Billing: RecordReadingAsync(each meter, last day)
    App->>Rooms: AddChargeAsync(Deposit, minus the room's deposit from the lease)
    App->>Billing: CreateInvoiceAsync(room, same period)
    Note right of Billing: only new usage and the tab: the period's<br/>rent and charges are already billed
    App->>Billing: IssueInvoiceAsync, PayAsync(negative = paid back), WriteNoteAsync
    App->>Rooms: MoveOutAsync(tenant), EndLeaseAsync(lease, last day, reason)
```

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
