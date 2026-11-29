# assistant

A personal AI assistant on Telegram. This is a fresh start: the architecture is being designed again, one decision at a time.

## Status

MVP in progress: electricity billing in Housing (ADR-08, ADR-09). The housing domain model is done and tested (ADR-10).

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
