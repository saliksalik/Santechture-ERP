# ADR 006 · React SPA + typed REST client

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

The frontend must present dense, keyboard-first operational grids (three-way match workbench,
trace control tower, approvals inbox) and stay in lockstep with a fast-moving API. Drift
between frontend and backend is the classic failure mode of a demo built fast.

## Options considered

1. **Blazor** — single language, but slower iteration for dense client-side interactivity and a
   smaller UI ecosystem for the showcase screens.
2. **Hand-written fetch + types maintained by hand** — drift guaranteed; the API changes weekly.
3. **React 19 SPA with types generated from the OpenAPI contract** — Vite dev server, TanStack
   Query for server state, TanStack Table for grids, and `openapi-typescript` +
   `openapi-fetch` so the client cannot compile against a stale contract. **(chosen)**

## Decision

React 19 + TypeScript + Vite SPA under `web/`. The TypeScript client types are generated from
`/openapi` (via `scripts/gen-api.sh`) and every fetch goes through `openapi-fetch` — a contract
change that breaks the UI breaks the typecheck, not production. TanStack Query owns server state
(caching, invalidation, optimistic updates); Playwright specs run against the running stack.

## Consequences

**What this forces in the codebase**

- `web/` Vite SPA with Tailwind v4; screens organised by module area.
- `scripts/gen-api.sh` — regenerates the typed client from the running API's OpenAPI document.
- `openapi-fetch` client as the single network boundary; no ad-hoc `fetch` calls.
- TanStack Query hooks per resource; TanStack Table for the dense grids.
- `web/e2e/*.spec.ts` Playwright suites per phase, run against Docker Compose in CI.

**Positive**

- API drift surfaces at typecheck time, not demo time.
- Server-state discipline (stale-while-revalidate, invalidation on mutation) is standardised.

**Negative**

- Two languages to master; mitigated by the generated types doing the glue.
- SPA means client-side routing/auth state — the refresh-token cookie flow is the documented
  session mechanism (SEC-004).
