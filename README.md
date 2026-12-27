# assistant

A personal AI assistant for a single operator. Housing handles rental properties and invoices. The standalone Telegram app has been retired. Telegram remains a planned channel.

## Status

| Part | State |
| --- | --- |
| Housing domain: areas, rooms, residents, documents (ID card, residence registration, contact detail, lease), charge types, meters, invoices by billing period, the room tab, payments, deposit | Done, tested |
| Housing database: PostgreSQL tables, encrypted personal fields | Done, tested on PostgreSQL |
| Housing use cases: small tasks (`RoomService`, `PersonService`, `InvoiceService`), the workflows (`BillingWorkflow`: bill and issue an area; `TenancyWorkflow`: take in, prepare a move-out, move out; `RetentionWorkflow`: the two-year purge), the owner's questions (`QueryWorkflow`), their ports on PostgreSQL; areas, rooms and charge types reached by code (ADR-41, ADR-42) | Done, tested |
| Housing gRPC API: contracts in `protos/`, the workflows and small tasks as RPCs, the owner in the `owner-id` header, rule codes as gRPC statuses, migrations, health check (ADR-46) | Done, tested over gRPC |
| Docker on the home server: one PostgreSQL with a database per service, the housing image built on the server, no published port, daily backups kept 30 days on the server and in an encrypted cloud copy (ADR-48) | Done, tried on the laptop |
| Assistant Domain and Application | Implemented and tested. Commands, model turns and scheduled work share task execution. |
| Assistant Infrastructure | PostgreSQL repositories tested in Docker. MCP and OpenAI, Claude and Gemini adapters tested with simulated HTTP. |
| Presentation and runtime | Next. No channel, host, scheduled worker or live Housing MCP endpoint is connected. |
| Other specialists (Secretary, Life, Finance, Market, Learning) | After the MVP |

## Presentation is next

Start with the [Presentation handoff](docs/domain-map.md#9-presentation-handoff).
It traces an authorized invoice lookup from a button or a text message and
lists the decisions still open for the first channel. See
[ADR-92](docs/decisions.md#adr-92--task-results-and-agent-turns) for execution and
[ADR-93](docs/decisions.md#adr-93--assistant-storage-and-external-adapters) for storage and adapters.

## Stack

Assistant and Housing use C# on .NET 10. Each has its own PostgreSQL schema
and targets a separate database. Only Housing is deployed by this Compose stack.
Housing exposes gRPC. The Assistant MCP client supports the
[Housing invoice read](contracts/README.md#assistant-integration).
The current Compose stack runs Housing, PostgreSQL and backups only.

## Layout

```text
Assistant.slnx                    the new Assistant and its shared contracts
src/Assistant.Domain/             assistants, memory, conversations and scheduled tasks
src/Assistant.Application/        AssistantRunner, TaskRunner and ports
src/Assistant.Infrastructure/     EF Core migrations, PostgreSQL repositories, MCP and LLM clients
tests/Assistant.Domain.Tests/     domain rules
tests/Assistant.Application.Tests/   runner behaviour with fake ports
tests/Assistant.Infrastructure.Tests/ PostgreSQL containers and simulated HTTP
tests/Assistant.Tests/            Housing invoice contract tests
contracts/                        Assistant messages and Housing invoice bindings
compose.yaml                      postgres, housing and backup on the home server (docs/operations.md)
.env.example                      settings for the current Compose stack
global.json                       builds with the .NET 10 SDK, also where a later one is installed
deploy/                           postgres/init-databases.sh (a database per service), backup/ (daily dumps, cloud copy)
services/housing/
├── Dockerfile                    the housing image, built from the repository root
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
├── src/Housing.Application/      Ports/: repositories, audit log, unit of work; Services/: HousingService, RoomService, PersonService, InvoiceService (small tasks); Workflows/: BillingWorkflow, TenancyWorkflow, RetentionWorkflow, QueryWorkflow, WorkflowException
├── src/Housing.Infrastructure/   Database/: HousingDbContext (EF Core, PostgreSQL), FieldCipher, protobuf stored values, Migrations/; Repositories/: the ports on PostgreSQL
├── src/Housing.Api/              Program.cs, HousingSetup (wiring), OwnerHeader, ErrorInterceptor; Rpcs/: one class per gRPC service; Wire/: messages to and from the use cases
├── protos/housing/v1/            types.proto, workflows.proto (Billing, Tenancy, Retention, Queries), tasks.proto (Rooms, Invoices, People)
└── tests/
    ├── Housing.Domain.Tests/
    ├── Housing.Application.Tests/      the use cases with fake ports
    ├── Housing.Infrastructure.Tests/   the mapping and the use cases on PostgreSQL in Docker (Testcontainers)
    └── Housing.Api.Tests/              real gRPC calls to the service in memory, on PostgreSQL in Docker
```

## Run the checks

Run the following checks from the repository root for `Assistant.slnx`, then
from `services/housing` for `Housing.slnx`.
The database tests need Docker running. CI also checks the
[shared contracts](contracts/README.md#generate-and-verify).

```bash
dotnet format --verify-no-changes
dotnet build
dotnet test
```

## Run Housing on the laptop

The service needs a PostgreSQL database and a field key, kept in user secrets (never in the repository). Once, from `services/housing`:

```bash
dotnet user-secrets --project src/Housing.Api set "ConnectionStrings:Housing" "Host=localhost;Database=housing;Username=housing;Password=<yours>"
```

```bash
dotnet user-secrets --project src/Housing.Api set "Housing:FieldKey" "$(openssl rand -base64 32)"
```

Then `dotnet run --project src/Housing.Api`: it brings the database up to date and listens for gRPC on `localhost:5000`. Every call but `People.AddOwner` needs the owner's id in the `owner-id` header. Losing the field key makes every encrypted field unreadable, so keep a copy of it outside the laptop.

## Run Housing and backups

Follow the [server instructions](docs/operations.md) for Docker Compose. The legacy `telegram` database is still initialized and backed up. There is no bot service in this configuration.

## Docs

| File | What it holds |
| --- | --- |
| [docs/domain-map.md](docs/domain-map.md) | Diagrams: the rings, the domain classes, the database tables, the move-in, billing, move-out and purge flows |
| [docs/requirements.md](docs/requirements.md) | What the assistant must do: the Housing MVP use cases and money rules |
| [docs/decisions.md](docs/decisions.md) | Architecture decisions (ADRs), newest last |
| [docs/conventions.md](docs/conventions.md) | Naming, structure, errors, tests, commits and pull requests |
| [docs/security.md](docs/security.md) | Security rules for every service and app |
| [docs/operations.md](docs/operations.md) | Running on the home server: setup, backups, updates, restore |
