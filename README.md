# assistant

A personal AI assistant on Telegram. A Secretary bot routes requests to specialist bots, and each specialist works through its own service. The first working version is **invoices for rented rooms** (Housing).

## Status

| Part | State |
| --- | --- |
| Housing domain: areas, rooms, residents, documents (ID card, residence registration, contact detail, lease), charge types, meters, invoices by billing period, the room tab, payments, deposit | Done, tested |
| Housing database: PostgreSQL tables, encrypted personal fields | Done, tested on PostgreSQL |
| Housing use cases: small tasks (`RoomService`, `PersonService`, `InvoiceService`), the workflows (`BillingWorkflow`: bill and issue an area; `TenancyWorkflow`: take in, prepare a move-out, move out; `RetentionWorkflow`: the two-year purge), the owner's questions (`HousingQueries`), their ports on PostgreSQL; areas, rooms and charge types reached by code (ADR-41, ADR-42) | Done, tested |
| Housing gRPC API (first migration) | Next |
| Telegram bot app | After the API |
| Other specialists (Secretary, Life, Finance, Market, Learning) | After the MVP |

## Next

1. **Housing gRPC API** (`src/Housing.Api`): the first EF Core migration, dependency injection (database context, field key from secrets, repositories, services, workflows), `.proto` contracts for the workflows and the small tasks that take codes, not ids (ADR-41), `HousingException` codes (with a workflow's problem list) mapped to gRPC statuses, and the read calls for `HousingQueries` (ADR-45); it listens only on the internal Docker network.
2. **Telegram bot app**: talks to the owner in their language, reads photos with the LLM (ADR-22), calls the workflows and asks the owner about the problems they report (see the "who does what" table in [requirements](docs/requirements.md)).

## Stack

C# .NET 10 (Python for the Market service later), Clean Architecture in each service, microservices over gRPC, PostgreSQL, Docker Compose on a home server, several LLM providers behind one interface (ADR-01 to ADR-07).

## Layout

```text
services/housing/
├── Housing.slnx
├── src/Housing.Domain/
│   ├── HousingException, HousingError, Codes
│   ├── Rooms/
│   │   ├── Entities/      Area, Room
│   │   └── RoomException
│   ├── People/
│   │   ├── Entities/      Person, Owner, Tenant, Document, IdentityCard, ResidenceRegistration, ContactDetail, Lease, DocumentFile
│   │   ├── ValueObjects/  LeaseParty, FileLocation
│   │   ├── Enums/         ContactKind, LocationKind
│   │   └── PersonException
│   └── Billing/
│       ├── Entities/      ChargeType, Charge, Meter, Invoice
│       ├── ValueObjects/  MeterReading, MeterSegment, Payment
│       ├── Enums/         ChargeMethod, ChargeStatus, InvoiceStatus
│       └── InvoiceException
├── src/Housing.Application/      Ports/: repositories, audit log, unit of work; Services/: HousingService, RoomService, PersonService, InvoiceService (small tasks); Workflows/: BillingWorkflow, TenancyWorkflow, RetentionWorkflow, WorkflowException; Queries/: HousingQueries
├── src/Housing.Infrastructure/   Database/: HousingDbContext (EF Core, PostgreSQL), FieldCipher, protobuf stored values; Repositories/: the ports on PostgreSQL
└── tests/
    ├── Housing.Domain.Tests/
    ├── Housing.Application.Tests/      the use cases with fake ports
    └── Housing.Infrastructure.Tests/   the mapping and the use cases on PostgreSQL in Docker (Testcontainers)
```

## Run the checks

From `services/housing` (the same checks CI runs on every pull request; the database tests need Docker running):

```bash
dotnet format --verify-no-changes
dotnet build
dotnet test
```

## Docs

| File | What it holds |
| --- | --- |
| [docs/domain-map.md](docs/domain-map.md) | Diagrams: the rings, the domain classes, the database tables, the move-in, billing, move-out and purge flows |
| [docs/requirements.md](docs/requirements.md) | What the assistant must do: the Housing MVP use cases and money rules |
| [docs/decisions.md](docs/decisions.md) | Architecture decisions (ADRs), newest last |
| [docs/conventions.md](docs/conventions.md) | Naming, structure, errors, tests, commits and pull requests |
| [docs/security.md](docs/security.md) | Security rules for every service and app |
