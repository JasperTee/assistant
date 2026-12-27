# Conventions

One name for one idea, everywhere: code, database, config, docs. If two names mean the same thing, one of them is wrong.
C# follows the [.NET naming guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/naming-guidelines); the root `.editorconfig` and `Directory.Build.props` make the build fail when a rule is broken (warnings are errors). Python in `services/market` will follow PEP 8 (Ruff).

## 1. Case

| What | Style | Example |
| --- | --- | --- |
| Class, record, struct, enum, namespace | `PascalCase` | `Invoice`, `ChargeMethod`, `Housing.Domain.Rooms` |
| Interface | `I` + `PascalCase` | `ILlmProvider` |
| Method, property, public constant | `PascalCase` | `CreateInvoice`, `ReceivedAt` |
| `static readonly` field, `const` | `PascalCase` | `RoomException.RoomAlreadyLet` |
| Parameter, local variable | `camelCase` | `meterValue`, `paidOn` |
| Private field | `_camelCase` | `_rooms`, `_charges` |
| File | the type it holds, one public type per file | `Invoice.cs` |
| Project | `<Service>.<Ring>` | `Housing.Domain`, `Assistant.Domain` |
| DB table | `snake_case`, plural | `invoices`, `meter_readings` |
| DB column, `.proto` field, YAML key | `snake_case`, same words as the C# property | `paid_on` ↔ `PaidOn` |
| Environment variable | .NET configuration path, `__` between sections | `Anthropic__ApiKey` |

Acronyms longer than two letters are written like words: `LlmProvider`, `HttpClient`; two-letter ones stay upper case: `IO`.

## 2. Ids

- Every id is a `Guid` v7 (`Guid.CreateVersion7()`): time-ordered, so PostgreSQL indexes stay fast (ADR-14). Ids are never shown to users; the app reaches areas, rooms and charge types by their codes, such as "AT1_P1" and "ELEC" (ADR-41).
- An object's **own** id is `Id`; a **reference** is `<Object>Id`: `RoomId`, `ChargeTypeId`, `MeterId`.
- A **code** is the short key the owner and the app use (`Code`: "AT1", "P1", "ELEC"); a room's full code joins its area's with `_` ("AT1_P1"). Codes go in and out of the service; ids stay inside it (ADR-41).
- Never `ID` or a vague `ItemId`.

## 3. Suffixes that carry meaning

| Kind of value | C# type | Suffix | Example |
| --- | --- | --- | --- |
| Moment in time | `DateTimeOffset` (stored in UTC) | `At` | `ReceivedAt` |
| Calendar date | `DateOnly` | `On` | `StartOn`, `PaidOn`, `DueOn` |
| Money | `decimal` | none: services are currency-neutral | `UnitPrice`, `Amount`, `Balance` |
| Count | `int` | `Count` | `RetryCount` |

Money is a `decimal`, never `double`, and it is exact: services never round; the app rounds when it shows or prints an amount, in the owner's currency (ADR-19).

## 4. Booleans

Read as a yes/no question: `Is`, `Has`, `Can`: `IsActive`, `IsPaid`, `IsInUse`.

## 5. Collections

Plural nouns: `Rooms`, `Payments`, `MeterReadings`. Objects expose read-only collections (`IReadOnlyList<T>`) and change them only through their own methods.

## 6. Methods

A method is one natural action, named by a verb the owner would use: `SignLease`, `MoveIn`, `Record`, `Issue`, `Pay`, `Void`. It sits on the thing that changes (`lease.End`, `meter.Record`, `invoice.Pay`); an action that changes only a person sits on the person (`tenant.MoveIn(room)`); creating something sits on whoever makes it (`owner.SignLease`) (ADR-20). Domain methods stay one action each. In the Application ring a small task (`RoomService`, `PersonService`, `InvoiceService`) is one action on one thing, and a workflow (`Workflows/`) does a whole job by calling the small tasks' internal steps and the domain's methods, loading each room once and checking every step before it saves once (ADR-42, ADR-47). Choosing and reminding belong to the app and its LLM.

| Verb | Meaning |
| --- | --- |
| `Add…` | Add a new child object (`AddRoom`, `AddChargeType`, `AddCharge`) |
| `Remove…` | Take away what was added, while nothing depends on it (`RemoveMeter`, `RemoveDraft`) |
| `Change…` / `Rename` | Change a value the owner set (`ChangeCode`, `ChangePrice`, `Rename`) |
| `Find…` | Look one up; returns `null` if missing |
| `Get…` | Look one up; throws the rule's "not found" if missing (`Lookups`) |
| `Create…` | Make a new object from the current data (`CreateInvoice`) |
| `Record` | Write down a fact (a meter reading) |

Methods that return `Task` end in `Async` and take a `CancellationToken` as the last parameter.

## 7. Classes

- Objects with behaviour are classes that guard their own rules (`Room`, `Invoice`); plain data is a `record` (`MeterReading`, `Payment`, `LeaseParty`).
- The Housing domain is split by **branch** first, the same three as the services and the exceptions (ADR-29): `Rooms/` (`RoomService`, `RoomException`), `People/` (`PersonService`, `PersonException`), `Billing/` (`InvoiceService`, `InvoiceException`). Inside a branch, by **kind**: `Entities/` (things with an id that change: `Room`, `Invoice`), `ValueObjects/` (values without an id: `MeterReading`, `LeaseParty`), `Enums/` (fixed choices: `ContactKind`). A branch's exception sits at its root; `HousingException` and `HousingError` sit at the root of the domain.
- Every folder is a namespace (`Housing.Domain.People.Entities`); projects import them with global usings in the `.csproj`.
- Housing Application has `Ports/` (repositories, audit log, unit of work), `Services/` (the small tasks), `Workflows/` (the workflows, the owner's questions in `QueryWorkflow`, `WorkflowException` and their records) (ADR-42, ADR-45).
- Assistant Domain groups conversations, memory and replies under `Assistants/`, and tasks, results and schedules under `Execution/`. Assistant Application keeps `AssistantRunner` and `TaskRunner` at its root and the interfaces they use under `Ports/`.

### Declaring variables (ADR-29)

- **No `var`.** Every variable says its type, and so does the right-hand side: `Room room = new Room(...)`, not `var room = ...` or `Room room = new(...)`. The build fails on `var` (`.editorconfig`).
- **A local variable whose class has an abstract parent is declared as that parent:** `Person tenant = new Tenant(...)`, `Document lease = Fake.Sign(...)`, `HousingException error = ...`. To use what only the subclass has, cast: `((Tenant)tenant).MoveIn(room)`. Parameters, properties and return types keep the concrete class (`SignLease(Room room, IReadOnlyList<Tenant> tenants, Lease lease)`).
- Finding by code or number is written once, in `Ports/Lookups.cs`: `areas.GetAsync(ownerId, "AT1")`, `rooms.GetAsync(ownerId, "AT1_P1")`, `invoices.GetAsync(ownerId, "2026-11-001")`, `area.TypeOf("ELEC")`, `room.MeterOf(type)`, `room.DraftOf(year, month)`; each says "not found" with its rule. `Get…` throws when missing, `Find…` returns `null`.
- Every repository query that starts from rooms, invoices or people goes through the owner filter in `Repositories/OwnerScope.cs` (`db.Rooms.Of(ownerId)`, `db.Invoices.Of(db, ownerId)`, `db.People.Of(ownerId)`), so another owner's data is never found.
- Interfaces (ports) are `I` + the role: `ILlmProvider`, `IRoomRepository`. Implementations are `<Technology><Role>`: `ClaudeLlmProvider`, `PostgresRoomRepository`.
- No `Manager`, `Helper`, `Utils`, `Data`, `Info` suffixes.

## 8. Errors (ADR-15)

- Each service has its own exceptions. Housing: `HousingException` → `RoomException` (1xx), `PersonException` (2xx), `InvoiceException` (3xx) in the domain, and `WorkflowException` (4xx) in the Application ring, which lists every problem a workflow found (ADR-42).
- Assistant has one abstract `AssistantException` with an `AssistantError(Code, Explanation)`. Domain rules live in `AgentException` (1xx) and `ExecutionException` (2xx). Application rules live in `RunnerException` (3xx). Infrastructure reports known integration failures through `InfrastructureException` (4xx). Keep cancellation distinct from adapter timeouts. Each kind checks the code range. Use a safe explanation by default and add a message only for useful facts.
- A removed rule's number is never used again. [ADR-92](decisions.md#adr-92--task-results-and-agent-turns) records a one-time reset for the replacement Assistant. The new numbering applies only to Assistant. Keep service codes separate through `ToolException`.
- Each rule is a `HousingError(Code, Explanation)` field inside its exception class, numbered like HTTP status codes.
- Pass a message only when it adds facts the caller may not know (the last reading, the other room, a date); otherwise the message is the rule's explanation.
- Mistakes in the calling code (null, negative price) stay .NET `ArgumentException`s.
- The gRPC API maps them to statuses in one place, `ErrorInterceptor` (ADR-46): a rule named `…NotFound` → NOT_FOUND, other rules → FAILED_PRECONDITION with the rule's number, argument mistakes → INVALID_ARGUMENT, a `SaveConflictException` from the unit of work → ABORTED. Database errors are translated in Infrastructure, never read by the API.

## 9. Words

- English only in code, docs and config. No abbreviations except well-known ones: `id`, `url`, `db`, `llm`.
- The project's words, used the same way everywhere:

  | Word | Means |
  | --- | --- |
  | owner | the landlord (`Owner`) |
  | tenant | a person who rents or lives in a room (`Tenant`) |
  | area | a rental area with rooms (`Area`), not a code area |
  | code | the short key of an area, a room or a charge type ("AT1", "AT1_P1", "ELEC"), next to its full name |
  | charge type | one kind of money in an area's list: rent, electricity, deposit, late penalty (`ChargeType`) |
  | charge | one amount of a charge type for one room, on its tab or an invoice; negative for a credit (`Charge`) |
  | document | the electronic copy of a paper a person keeps: ID card, residence registration, contact detail, lease (`Document`) |
  | lease | the rental contract, a document (`Lease`); its two parties as written are the owner (party A) and the tenant (party B), never "landlord" or "renter" |
  | tab | a room's list of the owner's charges waiting for its next invoice |
  | small task | an Application method that does one action on one thing, such as recording one reading |
  | workflow | a first-tier Application method that combines the small tasks: a whole job the owner asks for, such as billing an area, checked before it saves once, or a question read across rooms, people and invoices |
  | message / reply | what the owner sends / what the bot sends back |

## 10. Structure

```text
services/<service>/
├── <Service>.slnx
├── src/<Service>.Domain/          models, rules, exceptions; references nothing (ADR-05)
├── src/<Service>.Application/     use cases and their ports (repositories, unit of work); references only the domain
├── src/<Service>.Infrastructure/  database, external APIs
├── src/<Service>.Api/             gRPC entry point: Program.cs, the wiring, Rpcs/ (one class per gRPC service), Wire/ (messages to and from the use cases), ErrorInterceptor
├── protos/<service>/v1/           the .proto contracts the app shares
└── tests/<Service>.<Ring>.Tests/  one test project per ring with logic
```

Dependencies point inward only, enforced by project references: `Api → Infrastructure → Application → Domain`. Each service builds alone and has its own database (ADR-02). The root `Assistant.slnx` includes the Assistant domain, application and infrastructure in `src/`, tests in `tests/` and shared contracts in `contracts/`.

In the [Assistant solution](../Assistant.slnx), Infrastructure implements
Application ports. Application references Domain
and `Assistant.Contracts` for `RiskLevel`. Infrastructure references
`Housing.Contracts` for generated bindings and embeds the approved schemas.
Domain has no project references. Keep channel types, provider identifiers,
EF mappings and secrets outside the runners and domain.

Use `ExecutionTask.Id` to correlate a single invocation with `ToolResult.TaskId`.
Blocks in one model response share an `AgentReply.Id`. Keep native model call
IDs in the adapter. See [ADR-92](decisions.md#adr-92--task-results-and-agent-turns)
and [ADR-93](decisions.md#adr-93--assistant-storage-and-external-adapters).

- **Contracts:** one RPC per use case method with the same name; request `<Rpc>Request`; amounts as decimal text, days as "yyyy-MM-dd", areas, rooms and charge types by code; enum values prefixed with the enum's name (`CHARGE_METHOD_METERED`) and named like the domain's, so `Wire/` converts them by name (ADR-46).
- **Migrations:** a change to the model comes with a migration in the same commit, made from `services/housing` with `dotnet ef migrations add <WhatChanged> --project src/Housing.Infrastructure --output-dir Database/Migrations`; the test `Migrations_MatchTheModel` fails otherwise. For Assistant run the same command at the root with `--project src/Assistant.Infrastructure`. A migration already on `main` is never edited.

## 11. Tests

- One test class per class or concept: `<Name>Tests` (`InvoiceTests`, `PaymentTests`).
- Test names: `<Method>_<Situation>_<Expected>`, e.g. `Pay_MoreThanBalance_Throws`.
- Arrange, act, assert, with a blank line between them. Fake data only.
- A broken rule is checked with `Expect.Rule<TException>(rule, action)`, which checks both the exception and the rule.

## 12. Doc comments and comments

| What | Starts with | Example |
| --- | --- | --- |
| XML doc comment (`/// <summary>`) | capital letter, full sentence, ends with `.` | `/// <summary>Record a reading.</summary>` |
| Comment (`//`, `#`) | lower-case letter, no final `.` | `// the first invoice needs no reading` |

A `<param name="…">` must match a real parameter; the build checks it.

## 13. Commits

[Conventional Commits](https://www.conventionalcommits.org/): `<type>(<scope>): <summary>`, summary in the imperative, lower case, no final period, ≤ 72 characters.

| Type | Use for |
| --- | --- |
| `feat` | a new behaviour |
| `fix` | a bug fix |
| `refactor` | a change in structure, not behaviour |
| `test` | tests only |
| `docs` | docs only |
| `build` / `ci` | build settings / the CI pipeline |
| `chore` | tooling and config that do not change behaviour |

One commit per finished change, with its code, tests and docs together: not one giant commit, not a commit per tiny step. Every commit builds and passes the tests. A change to the model or to a flow updates its ADR and [domain-map.md](domain-map.md) in the same commit.

## 14. Branches and pull requests

`main` is protected. Changes go through a pull request. Branch protection requires the `housing` check. Verify both `housing` and `assistant` on an up-to-date branch before merging. History stays linear, and force-push and deletion are blocked, also for admins.

1. Branch from an up-to-date `main`: `<type>/<short-description>`, such as `feat/housing-invoices`.
2. Commit, then run the checks for each affected solution (repository root for Assistant, `services/housing` for Housing): `dotnet format --verify-no-changes`, `dotnet build`, `dotnet test`.
3. Push and open a PR with `gh pr create`; the title is the main change in commit format.
4. Merge with **Rebase and merge**; the branch is deleted.

One PR, one purpose. Always branch from `main`: never open a PR on top of another PR's branch.
