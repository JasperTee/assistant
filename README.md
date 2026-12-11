# assistant

A personal AI assistant on Telegram. A Secretary bot routes requests to specialist bots, and each specialist works through its own service. The first working version is **invoices for rented rooms** (Housing).

## Status

| Part | State |
| --- | --- |
| Housing domain: areas, rooms, residents, documents (ID card, residence registration, contact detail, lease), charge types, meters, invoices by billing period, the room tab, payments, deposit | Done, tested |
| Housing database: PostgreSQL tables, encrypted personal fields | Done, tested on PostgreSQL |
| Housing use cases: small tasks (`RoomService`, `PersonService`, `InvoiceService`), the workflows (`BillingWorkflow`: bill and issue an area; `TenancyWorkflow`: take in, prepare a move-out, move out; `RetentionWorkflow`: the two-year purge), the owner's questions (`QueryWorkflow`), their ports on PostgreSQL; areas, rooms and charge types reached by code (ADR-41, ADR-42) | Done, tested |
| Housing gRPC API: contracts in `protos/`, the workflows and small tasks as RPCs, the owner in the `owner-id` header, rule codes as gRPC statuses, migrations, health check (ADR-46) | Done, tested over gRPC |
| Docker on the home server: one PostgreSQL with a database per service, the housing image built on the server, no published port, daily backups kept 30 days on the server and in an encrypted cloud copy (ADR-48) | Done, tried on the laptop |
| Telegram app: one program for every bot, the Housing bot answers only its owner, its own database, in Docker beside Housing (ADR-56); the LLM understands the owner's words and answers in the language of each message, within a monthly limit (ADR-58) | Started, tested |
| Other specialists (Secretary, Life, Finance, Market, Learning) | After the MVP |

## Next

1. **Telegram app**: talks to the owner in their language, reads messages, photos and the Excel workbook (ADR-22, ADR-57), stores every file (the papers' scans, encrypted, and each issued invoice as a PNG whose location Housing records, ADR-49 and ADR-52), calls the workflows and asks the owner about the problems they report (see the "who does what" table in [requirements](docs/requirements.md)).

## Stack

C# .NET 10 (Python for the Market service later), Clean Architecture in each service, microservices over gRPC, PostgreSQL, Docker Compose on a home server, several LLM providers behind one interface (ADR-01 to ADR-07).

## Layout

```text
compose.yaml                      postgres, housing, telegram, backup on the home server (docs/operations.md)
.env.example                      the names of every secret; the values live in .env, never committed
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
apps/telegram/
├── Dockerfile                    the app's image, built from the repository root
├── TelegramApp.slnx
├── src/TelegramApp.Application/      HousingBot: what the bot does with a message; LimitedLlm, Words, FixedWords, ShortMemory (ADR-58); Ports/
├── src/TelegramApp.Infrastructure/   Clients/: Telegram, Claude, Housing over gRPC; Database/: TelegramDbContext (EF Core, PostgreSQL), Migrations/
├── src/TelegramApp.Bot/              Program.cs, TelegramSetup (wiring), BotWorker (keeps the bots running)
└── tests/
    ├── TelegramApp.Application.Tests/      the bot, its words and its memory with fake ports
    └── TelegramApp.Infrastructure.Tests/   the Telegram, Claude and gRPC clients, and the database on PostgreSQL in Docker
```

## Run the checks

From `services/housing` and from `apps/telegram` (the same checks CI runs on every pull request; the database tests need Docker running):

```bash
dotnet format --verify-no-changes
dotnet build
dotnet test
```

## Run the service on the laptop

The service needs a PostgreSQL database and a field key, kept in user secrets (never in the repository). Once, from `services/housing`:

```bash
dotnet user-secrets --project src/Housing.Api set "ConnectionStrings:Housing" "Host=localhost;Database=housing;Username=housing;Password=<yours>"
```

```bash
dotnet user-secrets --project src/Housing.Api set "Housing:FieldKey" "$(openssl rand -base64 32)"
```

Then `dotnet run --project src/Housing.Api`: it brings the database up to date and listens for gRPC on `localhost:5000`. Every call but `People.AddOwner` needs the owner's id in the `owner-id` header. Losing the field key makes every encrypted field unreadable, so keep a copy of it outside the laptop.

## Run the Telegram app on the laptop

It needs a PostgreSQL database `telegram`, the bot's token, your Telegram user id and a key for Claude's API ([how to get them](docs/operations.md#once-set-up-the-server)), kept in user secrets. Once, from `apps/telegram`:

```bash
dotnet user-secrets --project src/TelegramApp.Bot set "ConnectionStrings:Telegram" "Host=localhost;Database=telegram;Username=telegram;Password=<yours>"
```

```bash
dotnet user-secrets --project src/TelegramApp.Bot set "Telegram:OwnerId" "<your Telegram user id>"
```

The token and the key are asked for without showing them, so they stay out of the shell's history:

```bash
read -rs TOKEN && dotnet user-secrets --project src/TelegramApp.Bot set "Telegram:HousingToken" "$TOKEN" > /dev/null; unset TOKEN
```

```bash
read -rs KEY && dotnet user-secrets --project src/TelegramApp.Bot set "Anthropic:ApiKey" "$KEY" > /dev/null; unset KEY
```

Then `DOTNET_ENVIRONMENT=Development dotnet run --project src/TelegramApp.Bot`. It looks for the housing service on `localhost:5000`, and says so when that does not answer.

## Run everything

On the home server everything runs with Docker Compose from the repository root; see [docs/operations.md](docs/operations.md).

## Docs

| File | What it holds |
| --- | --- |
| [docs/domain-map.md](docs/domain-map.md) | Diagrams: the rings, the domain classes, the database tables, the move-in, billing, move-out and purge flows |
| [docs/requirements.md](docs/requirements.md) | What the assistant must do: the Housing MVP use cases and money rules |
| [docs/decisions.md](docs/decisions.md) | Architecture decisions (ADRs), newest last |
| [docs/conventions.md](docs/conventions.md) | Naming, structure, errors, tests, commits and pull requests |
| [docs/security.md](docs/security.md) | Security rules for every service and app |
| [docs/operations.md](docs/operations.md) | Running on the home server: setup, backups, updates, restore |
