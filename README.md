# assistant

A personal AI assistant on Telegram. This is a fresh start: the architecture is being designed again, one decision at a time.

## Status

MVP in progress: monthly invoices in Housing (ADR-11). Parts 1 and 2 of 3 are done: areas, rooms, leases, residents and residence registration (ADR-12); charge items, meters and monthly invoices (ADR-13). Next: payments and the deposit at move-out.

## Run the checks

From `services/housing`:

```bash
dotnet format --verify-no-changes
dotnet build
dotnet test
```

## Docs

| File | What it holds |
| --- | --- |
| `docs/requirements.md` | Features, carried over from the first version for review |
| `docs/conventions.md` | Naming and style, carried over from the first version for review |
| `docs/security.md` | Security rules that hold whatever the design |
| `docs/decisions.md` | Architecture decisions (ADRs) |
