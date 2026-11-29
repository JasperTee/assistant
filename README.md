# assistant

A personal AI assistant on Telegram. A Secretary bot routes requests to specialist bots, and each specialist works through its own service. The first working version is **monthly invoices for rented rooms** (Housing).

## Status

| Part | State |
| --- | --- |
| Housing domain: areas, rooms, residents, documents (ID card, residence registration, contact detail, lease), fees, meters, monthly invoices, the room tab, payments, deposit | Done, tested |
| Housing database: PostgreSQL tables, encrypted personal fields | Done, tested on PostgreSQL |
| Housing use cases (`RoomService`, `PersonService`, `InvoiceService`) | Next |
| Housing gRPC API | After the use cases |
| Telegram bot app | After the API |
| Other specialists (Secretary, Life, Finance, Market, Learning) | After the MVP |

## Stack

C# .NET 10 (Python for the Market service later), Clean Architecture in each service, microservices over gRPC, PostgreSQL, Docker Compose on a home server, several LLM providers behind one interface (ADR-01 to ADR-07).

## Layout

```text
services/housing/
├── Housing.slnx
├── src/Housing.Domain/
│   ├── Areas/       Area, Room, Lease, LeaseParty, DepositReturn, FirstInvoice
│   ├── People/      Person, Owner, Tenant
│   ├── Documents/   Document, IdentityCard, ResidenceRegistration, ContactDetail, DocumentFile, FileLocation, LocationKind
│   ├── Fees/        Fee, FeeMethod
│   ├── Meters/      Meter, MeterReading, MeterSegment, SplitMode
│   ├── Invoices/    Invoice, ChargeItem, ChargeItemStatus, Payment, InvoiceStatus
│   └── Exceptions/  HousingException, RoomException, PersonException, InvoiceException, HousingError
├── src/Housing.Application/      HousingDb: the database as the use cases see it
├── src/Housing.Infrastructure/   Database/: PostgresHousingDb, FieldCipher, protobuf stored values
└── tests/
    ├── Housing.Domain.Tests/
    └── Housing.Application.Tests/   against PostgreSQL in Docker (Testcontainers)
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
| [docs/requirements.md](docs/requirements.md) | What the assistant must do: the Housing MVP use cases and money rules |
| [docs/decisions.md](docs/decisions.md) | Architecture decisions (ADRs), newest last |
| [docs/conventions.md](docs/conventions.md) | Naming, structure, errors, tests, commits and pull requests |
| [docs/security.md](docs/security.md) | Security rules for every service and app |
