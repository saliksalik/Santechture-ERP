# ADR 002 · PostgreSQL as single OLTP store

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

The system needs relational integrity for ledgers, trace ancestry and the audit chain:
append-only tables, partial unique indexes, row-level locks and recursive CTEs for BOM
explosion. It must run on-premise without licence cost and must be reproducible in tests.

## Options considered

1. **SQL Server** — familiar enterprise engine, but licence cost and on-premise friction.
2. **A document store (MongoDB etc.)** — flexible payloads, but no cross-document constraints
   for ledger balances or duplicate-scan rejection.
3. **PostgreSQL 16** — relational core with JSONB for document-shaped payloads, partial unique
   indexes, triggers and advisory locks, free and on-premise. **(chosen)**

## Decision

PostgreSQL 16 as the single OLTP store. Twelve schemas, EF Core migrations per module, integrity
enforced by constraint and trigger where it must be tamper-resistant. JSONB stores canonical
event snapshots and outbox payloads. Integration tests run against Testcontainers PostgreSQL 16,
not an in-memory fake.

## Consequences

**What this forces in the codebase**

- `src/Shared/Migrations` — one versioned migration set covering all twelve schemas.
- Immutability triggers: `audit.forbid_mutation()`, `finance.forbid_posted_change()` and the
  stock-ledger guard reject UPDATE/DELETE on append-only tables.
- `finance.assert_balanced()` forces every journal to balance before it can be saved.
- `uq_unit_consumed_once` — a partial unique index that turns duplicate-scan rejection into a
  database race (409 `TRACE_DUPLICATE_SCAN`), not a UI check.
- `pg_advisory_xact_lock` usage in the audit append path (ADR 003) serialises chain writers.
- Recursive CTE for multi-level BOM explosion in MRP.

**Positive**

- One engine to operate, back up (`scripts/backup.sh`) and restore (`scripts/restore-drill.sh`).
- The audit chain, trace ancestry and ledger all live where their invariants are enforceable.
- Testcontainers gives tests the same engine as production.

**Negative**

- JSONB is not a replacement for a search engine; reporting uses materialised snapshots
  (`reporting.snapshots`) to stay on SQL.
- pgAudit is not installed in the reference stack — application-level audit covers application
  events (SEC-075 recorded Out with rationale).
