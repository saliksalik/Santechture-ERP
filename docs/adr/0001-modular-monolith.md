# ADR 001 · Modular monolith over microservices

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

The guide scopes a vertical-slice ERP with twelve business capabilities (identity, workflow,
audit, procurement, inventory, sales, production, maintenance, finance, quality, trace,
reporting) to be built by one developer part-time and demonstrated end-to-end. The domain is
strongly transactional: a stock issue, its GL posting and its audit event must commit or roll
back together.

## Options considered

1. **Microservices** — one service per module, separate databases, message bus between them.
2. **Single flat application** — one project, one schema, shared everything.
3. **Modular monolith** — one process, one transaction boundary, but each module owns its
   schema, its migrations and its public contract. **(chosen)**

## Decision

Build a .NET 10 modular monolith. Twelve projects under `src/Modules/`, one `Api` process and
one `Worker` process. Modules communicate only through public contracts; there are no
cross-module table reads. Side effects travel through the transactional outbox (ADR 004), not
synchronous RPC.

## Consequences

**What this forces in the codebase**

- `src/Modules/` — one project per module; `Composition` wires them into the host.
- Twelve PostgreSQL schemas (`iam`, `workflow`, `audit`, `procurement`, `inventory`, `sales`,
  `production`, `maintenance`, `finance`, `quality`, `trace`, `reporting`), one EF Core migration
  set in `src/Shared/Migrations`.
- Cross-module operations (GRN → stock ledger → accrual journal → audit event) run in one
  database transaction — no distributed-transaction machinery exists or is needed.

**Positive**

- One deployable unit; Testcontainers integration tests exercise real PostgreSQL and Redis in
  one stack.
- The seam for a future service extraction is already drawn: schema ownership + public
  contracts mean a module can be lifted out without rewriting its neighbours.
- Audit chain, workflow transitions and ledger postings are strongly consistent.

**Negative**

- Horizontal scale-out of a single hot module is not possible without extraction; acceptable
  because the single-host scope is explicit (TECH-002/TECH-003 are documented as out of scope).
- Discipline is required to keep modules from importing each other's entities; enforced by
  review and by the module-contract pattern.
