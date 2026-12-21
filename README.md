# Santechture ERP

Mini-ERP + Track & Trace for telecom infrastructure & SATCOM — a modular monolith (.NET 10, PostgreSQL 16, Redis 7) with a React 19 front end.

**Status:** Phase 0 (Foundation) complete · Phase 1 (Identity, Workflow & Audit) complete — see [docs/phase-1-evidence.md](docs/phase-1-evidence.md) and [docs/PHASE-1-TODO.md](docs/PHASE-1-TODO.md)

## Architecture

```mermaid
flowchart TB
    subgraph Experience
        Web[React 19 SPA]
        Scalar[API Console /scalar]
    end
    subgraph Edge
        Nginx[NGINX 1.27 · TLS · SPA · /api proxy]
    end
    subgraph App[.NET 10 modular monolith]
        Api[Santechture.Api]
        Worker[Santechture.Worker]
        Modules[12 modules: Iam · Workflow · Audit · Procurement · Inventory · Sales · Production · Maintenance · Finance · Quality · Trace · Reporting]
    end
    subgraph Data
        PG[(PostgreSQL 16 · 12 schemas)]
        Redis[(Redis 7)]
    end
    subgraph Observability
        OTel[OTel Collector] --> Prom[Prometheus] --> Graf[Grafana]
        Vector[Vector] --> SIEM[SIEM-ready JSON logs]
    end
    Web --> Nginx --> Api
    Scalar --> Api
    Api --> PG
    Api --> Redis
    Worker --> PG
    Worker --> Redis
    Api --> OTel
    Api --> Vector
```

## Quick start

Prerequisites: .NET SDK 10, Docker Desktop (Compose v2), Node 22 + pnpm 9, Python 3.12.

```bash
scripts/up.sh        # builds images, starts the stack, migrates and seeds the demo data
```

| URL | What |
|---|---|
| https://localhost | Web app (self-signed dev certificate) |
| https://localhost/scalar | Interactive OpenAPI reference |
| https://localhost/health/ready | Readiness probe (PostgreSQL + Redis) |
| http://localhost:9090 | Prometheus (dev) |
| http://localhost:3000 | Grafana (dev, admin / santechture_grafana_dev) |

Seeded demo admin (local seed only): `admin@santechture.local` / `Santechture#Admin2026`

On first sign-in the admin is prompted to set up an authenticator app (TOTP). Subsequent admin sign-ins require the 6-digit code; run `scripts/reset.sh` to return to a fresh database.

Other scripts: `scripts/down.sh`, `scripts/reset.sh`, `scripts/seed.sh`, `scripts/gen-api.sh`, `scripts/test.sh`, `scripts/verify-phase1.mjs`, `scripts/coverage-summary.mjs`.

Phase 1 exit demo (against a freshly seeded stack): `NODE_TLS_REJECT_UNAUTHORIZED=0 node scripts/verify-phase1.mjs`

## Phase 1 capabilities

- **Identity & sessions:** Argon2id passwords, policy + reuse checks, lockout, 15-minute RS256 JWT, rotating HttpOnly refresh cookie with reuse detection, idle/absolute timeouts, max concurrent sessions, Redis denylist, forced logout.
- **MFA (TOTP):** QR enrollment, hashed single-use recovery codes, challenge login for privileged access, short-lived step-up token (`X-MFA-Token`) for role and user administration.
- **RBAC + SoD:** permission catalogue (`module.resource.action`), role and user admin APIs, time-bound access grants, separation-of-duties rules returning `DUTY_CONFLICT`, maker-checker (creator cannot approve own request).
- **Workflow engine:** versioned JSON definitions with sequential, parallel and conditional steps, SLA due dates, delegation with expiry, escalation job, outbox events per step, gap-free document numbers (`WF-2026-000001`).
- **Hash-chained audit log:** EF Core interceptor captures before/after, actor, role, IP, user agent and correlation ID; `audit.append_event` serializes appends with an advisory lock and SHA-256 chain hash; triggers block UPDATE/DELETE/TRUNCATE; verify endpoint + nightly checkpoint job.
- **Screens:** Login + MFA, Users, Roles & Permissions, Workflow Definitions, Approvals Inbox, Sessions Monitor, Audit Explorer (screenshots in `docs/screenshots/`).
- **Worker:** outbox dispatcher (5s), workflow escalation (15m), nightly audit verification + checkpoint (24h).

## Layout

```
src/Api            .NET 10 Minimal API host (health, OpenAPI/Scalar, OTLP/Prometheus, CLI: migrate | seed | openapi)
src/Worker         Background worker host (outbox, workflow escalation, audit verifier)
src/Composition    Root composition: DbContext + Redis + 12 modules + seeders
src/Shared         Shared kernel: DbContext, migrations, numbering, field encryption, seed runner, module contract
src/Modules/*      12 module class libraries (Iam, Workflow, Audit implemented in Phase 1)
tests/Unit         xUnit + AwesomeAssertions
tests/Integration  xUnit + Testcontainers (PostgreSQL 16, Redis 7) + WebApplicationFactory
web/               React 19 + TypeScript + Vite 6 + Tailwind v4 SPA
deploy/            docker-compose.yml, NGINX config, observability configs
tools/scan-sim     Device simulator placeholder (real simulator in Phase 4)
scripts/           up · down · reset · seed · gen-api · test · verify-phase1.mjs
docs/              Phase evidence, coverage matrix and Phase 1 checklist
```

## Verification commands

```bash
dotnet test src/Santechture.sln -c Release
scripts/gen-api.sh    # exports artifacts/openapi.json and regenerates web/src/lib/api/schema.d.ts
(cd web && pnpm typecheck && pnpm build)

# Browser E2E (Playwright: auth, approvals, audit) — needs a freshly reset stack
scripts/reset.sh
(cd web && pnpm e2e)

# Merged line coverage from unit + integration test runs
dotnet test tests/Unit/Santechture.Tests.Unit.csproj -c Release --collect:"XPlat Code Coverage" --results-directory artifacts/coverage/unit
dotnet test tests/Integration/Santechture.Tests.Integration.csproj -c Release --collect:"XPlat Code Coverage" --results-directory artifacts/coverage/integration
node scripts/coverage-summary.mjs artifacts/coverage/unit artifacts/coverage/integration
```

## Configuration

Connection strings live in `src/Api/appsettings.json` for local runs and are overridden by environment variables in Compose
(`ConnectionStrings__Postgres`, `ConnectionStrings__Redis`). Copy `.env.example` to `.env` to change local Compose passwords.

MFA TOTP secrets are encrypted at rest with AES-256-GCM using key material from `Security:EncryptionKey`; override it with `Security__EncryptionKey` outside local development.
