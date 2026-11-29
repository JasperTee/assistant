# Decisions (ADRs)

One entry per architecture decision, newest last. The owner makes each decision; this file records it.

| ADR | Decision | Date |
| --- | --- | --- |
| [01](#adr-01--c-net-with-python-for-market) | C# .NET, with Python for market | 2026-11-29 |
| [02](#adr-02--microservices-over-grpc) | Microservices over gRPC | 2026-11-29 |
| [03](#adr-03--a-secretary-bot-and-specialist-bots) | A Secretary bot and specialist bots | 2026-11-29 |
| [04](#adr-04--postgresql) | PostgreSQL | 2026-11-29 |
| [05](#adr-05--clean-architecture-inside-each-c-service) | Clean Architecture inside each C# service | 2026-11-29 |
| [06](#adr-06--several-llm-providers-behind-one-interface) | Several LLM providers behind one interface | 2026-11-29 |
| [07](#adr-07--docker-compose) | Docker Compose | 2026-11-29 |
| [08](#adr-08--mvp-electricity-bills-in-housing) | MVP: electricity bills in Housing | 2026-11-29 |
| [09](#adr-09--electricity-billing-rules) | Electricity billing rules | 2026-11-29 |
| [10](#adr-10--housing-domain-model) | Housing domain model | 2026-11-29 |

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

- **Context:** Secretary, Life, Housing, Finance and Market are all wanted, but building them all before anything works is too much at once.
- **Chosen:** the first working version is **electricity billing in Housing**: work out each room's share of the electricity bill. Only the owner uses it.
- **Then:** the Secretary and the other specialists (Life, Finance, Market), then Learning. The billing rules are decided by the owner before any code (a new ADR).

## ADR-09 — Electricity billing rules

- **Context:** the MVP (ADR-08) works out each room's electricity charge. The owner set the rules below.
- **Chosen:**
  - **Meters:** each room has its own sub-meter. A room's usage is its reading this month minus its reading last month, in kWh.
  - **Price:** one fixed price per kWh in VND, set by the owner in config. It does not depend on the provider's bill.
  - **Shared costs:** the daily supply charge and the shared areas are paid by the owner, not split across rooms.
  - **Period:** monthly; the owner records every room's reading once a month.
  - **Moving out:** the meter is read on the move-out day and the leaving tenant pays up to that reading at once. A new tenant starts from a reading taken on the move-in day.
  - **Empty room:** usage between a move-out reading and the next move-in reading is paid by the owner.
  - **Readings:** the owner types them ("P1 12345, P2 23456") or sends a photo of the meter. The LLM only reads the numbers; the bot repeats them back and the owner confirms before anything is calculated. All arithmetic is done in code, never by the LLM.
  - **Rounding:** each room's charge is rounded to the nearest 1,000 VND, only at the last step. An amount exactly halfway (…500) goes to the even thousand (banker's rounding, `MidpointRounding.ToEven`, the C# default).
  - **Output:** a table for the owner: room, previous and current reading, kWh, charge.
- **Checks:** a reading lower than last month's (meter replaced or a typo) stops the calculation and the bot asks the owner; it never guesses.
- **Example** (fake numbers, price 3,500 VND/kWh):

  | Room | Last month | This month | kWh | Charge |
  | --- | --- | --- | --- | --- |
  | P1 | 1,200 | 1,315 | 115 | 402,000 VND (402,500 halfway, to even) |
  | P2 | 980 | 1,042 | 62 | 217,000 VND |

## ADR-10 — Housing domain model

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
