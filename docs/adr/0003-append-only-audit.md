# ADR 003 · Append-only ledgers + hash-chained audit

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

An ERP's credibility rests on not being able to quietly edit history. A posted journal, a stock
movement or an audit event must be provably as-written, and any tampering must be detectable by
an independent verifier — including tampering by an administrator with database access.

## Options considered

1. **Application-level soft deletes and "edited by" columns** — reversible and not provable;
   an administrator can rewrite both the row and the metadata.
2. **External WORM storage** — strong, but a second system to run on-premise.
3. **Append-only tables + database triggers + hash chaining** — every event is a new row, the
   database itself refuses UPDATE/DELETE, and each row's hash links to the previous one, with
   nightly checkpoints anchoring the tip. **(chosen)**

## Decision

Append-only ledger tables (`inventory.stock_ledger`, `finance.journal_line`, `audit.audit_events`)
with triggers that reject UPDATE and DELETE. Audit events store `event_hash = SHA-256(prev_hash
|| canonical_json)`, appended under a PostgreSQL advisory lock so concurrent writers cannot fork
the chain. Corrections are reversing entries, never edits. Nightly checkpoints record the chain
head so a verifier can compare after a restore. The claim is **tamper-evident**, not tamper-proof:
a superuser could drop triggers, which is exactly why checkpoints and the forwarded SIEM copy
exist.

## Consequences

**What this forces in the codebase**

- `audit.append_event(jsonb)` helper — serialises the event, takes `pg_advisory_xact_lock`, reads
  the previous hash, stores `event_hash`/`prev_hash`.
- `audit_checkpoints` — daily anchor rows holding the chain head.
- `GET /api/v1/audit/verify` — recomputes every link and reports the first broken event.
- `AuditChainTamperTests` — flips one byte and proves verification fails at that event.
- Stock ledger and journal-line immutability triggers; closed fiscal periods reject postings
  with `PERIOD_LOCKED`.
- Advisory locks also serialise PR/PO submit (double-submit protection) — the same primitive,
  same pattern.

**Positive**

- Independent verification with one endpoint; no trust in the application required.
- Database-level guards survive any application bug.

**Negative**

- No row is ever updated — volume grows; partition-by-month design (guide §08) is the mitigant.
- "Verifier before restore" workflow depends on discipline documented in the runbook.
