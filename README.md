# Santechture ERP

Mini-ERP + Track & Trace for telecom infrastructure & SATCOM — a modular monolith (.NET 10, PostgreSQL 16, Redis 7) with a React 19 front end.

**Status:** Phase 0 (Foundation) complete · Phase 1 (Identity, Workflow & Audit) complete · Phase 2 (Procure-to-Pay, Inventory & GL) complete · Phase 3 (Production, Costing & Maintenance) complete · Phase 4 (Track & Trace + Quality) complete · Phase 5 (Order-to-Cash, Fixed Assets & Reporting) complete — see [docs/phase-1-evidence.md](docs/phase-1-evidence.md), [docs/PHASE-1-TODO.md](docs/PHASE-1-TODO.md), [docs/phase-2-evidence.md](docs/phase-2-evidence.md), [docs/phase-3-evidence.md](docs/phase-3-evidence.md), [docs/phase-4-evidence.md](docs/phase-4-evidence.md) and [docs/phase-5-evidence.md](docs/phase-5-evidence.md)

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
        PG[(PostgreSQL 16 · 14 schemas)]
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
| https://localhost/scalar | Interactive OpenAPI reference (demo stack only - `Api:EnableApiDocs`) |
| https://localhost/health/ready | Readiness probe (PostgreSQL + Redis) |
| http://localhost:9090 | Prometheus (dev only - set `EXPOSE_DEV_PORTS=1` in `deploy/.env`) |
| http://localhost:3000 | Grafana (dev only - credentials generated into `deploy/.env`) |

`scripts/up.sh` generates `deploy/.env` with random local passwords (Postgres, Redis, Grafana) when it does not exist, and starts the stack with **no host port publishes** for databases and observability tools. To expose localhost ports for direct-run development (PostgreSQL 5432, Redis 6379, Prometheus 9090, Grafana 3000, OTLP 4317/4318), set `EXPOSE_DEV_PORTS=1` in `deploy/.env`.

Seeded demo admin (demo seed only): `admin@santechture.local` / `Santechture#Admin2026`. The demo seeder is disabled outside Development unless `Seeding:AllowSeed=true` is set explicitly (demo stacks only - it creates well-known credentials).

On first sign-in the admin is prompted to set up an authenticator app (TOTP). Subsequent admin sign-ins require the 6-digit code from the authenticator; run `scripts/reset.sh` to return to a fresh database.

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

## Phase 2 capabilities

- **Finance & GL:** double-entry posting engine (balanced journals, fiscal period lock), chart of accounts, tax rules, budgets, journal register, trial balance, budget vs actual and AP reconciliation against the AP subledger.
- **Inventory:** item/store/bin/batch masters with UOM conversion and match tolerances, append-only stock ledger enforced by PostgreSQL triggers, FIFO/FEFO issues, status changes, scan-validated two-step transfers, cycle count adjustments with independent approval, min/expiry/slow alerts, replenishment suggestions and landed-cost value adjustments.
- **Procurement:** vendors with blacklist, purchase requisitions (mandatory attachment, budget check, amount-based workflow), purchase orders from approved PRs with maker-checker, pre-audit gate and printable view, goods receipts (batch/expiry/QC hold) and returns, three-way match workbench with tolerances and release-with-reason, payment proposals with workflow approval and GL settlement.
- **Screens:** Vendors, Requisitions, Purchase Orders, Goods Receipts, Three-Way Match, Payment Proposals, Stock On-hand, Stock Ledger, Transfers, Counts & Replenishment, Item & Location Masters, Finance Overview, Journals, Budgets, Accounts & Periods (Phase 2 flow screenshots in `docs/screenshots/phase2-*.png`).

## Phase 3 capabilities

- **Production:** work centres with labour/overhead rates, multi-level BOMs with routing operations and scrap allowance, recursive standard cost roll-up (sub-assemblies valued from their own BOM), production order lifecycle (`planned → released → in_progress → received → closed`), FIFO material issue to WIP (Dr 1410 / Cr 1300), operation confirmation absorption, output receipt with scrap and batch (Dr 1310 / Cr 1410 + Cr 2190), order variance decomposition (price, usage, yield, labour, overhead, rate), MRP-lite multi-level explosion with one-click draft purchase requisition, MES-lite device postback (`X-Api-Key`) and OEE-lite by order/crew.
- **Maintenance:** hierarchical asset register (region → site → tower → shelter → equipment → component) with CBM thresholds, corrective/preventive/breakdown/calibration work orders, spare-part issue through Inventory FIFO (Dr 5100 / Cr 1300), breakdown RCA enforcement (failure code, cause code, RCA text), labour and downtime capture, recurring preventive schedules with hourly worker generation, reliability metrics (MTBF, MTTR, availability, PM compliance, maintenance cost) and CBM-lite sensor ingestion (`X-Api-Key`) that auto-raises corrective work orders on threshold breach.
- **Platform:** IAM device API keys (`iam.api_keys`, SHA-256 hashed, scoped, revocable, `/api/v1/api-keys`), permissions 032–037, GL accounts 1310/1410/2190, document prefixes `PRO`/`MWO`, worker `pm-scheduler`.
- **Screens:** Production Orders, BOM & Routing, MRP & Shortages, Costing & Variance, Maintenance Board, Asset Register, Machine Health (Phase 3 screenshots in `docs/screenshots/phase3-*.png`).

## Phase 4 capabilities

- **Track & Trace:** configurable routes with stage-level inspection gates, product→route mapping and deterministic serials (`PREFIX-YYYY-NNNNNN`, QR payload `T1|type|year|seq|check`) across device, kit, carton, crate, pallet and asset patterns; supplier carton receipts with declared/counted discrepancy exceptions; label printing with reprint reason + audit; high-throughput scan engine (`in`/`out`/`consume`/`pack`/`unpack`/`qc`/`decommission`) with device API-key auth (`X-Api-Key` scope `trace.scan.write`) or JWT, mandatory idempotency keys, duplicate detection (`409 TRACE_DUPLICATE_SCAN` with original event + open exception), unknown unit/stage and out-of-sequence guards, unit- and stage-level holds (`HOLD_ACTIVE`), QC gate (`QC_GATE_BLOCKED` until an accepted inspection recorded since stage entry), MFA step-up overrides with reason + independent second approver (`override`/`rescan`), pack/unpack hierarchy with cascading stage movement, asset tag + serial range derivation at ACCEPTANCE, governed decommission (QC disposition, witness, approver, disposition), batch scans (up to 500), live control tower KPI/funnel/feed and zero-variance stage reconciliation; `tools/scan-sim` device simulator (valid scans, duplicate and out-of-sequence injection).
- **Quality:** defect codes, sampling plans with lot-size lookup, inspection templates + checklist items, stage inspections (`QCI-*`) and dispositions (`accept`/`rework`/`block`/`reject`), auto-raised NCMs (`NCM-*`) on block/reject, CAPA actions (`CAPA-*`) with evidence-backed closure that closes/reopens the parent NCM, defect Pareto and quality analytics (pass rate, open NCMs, CAPA closure rate, 14-day trend).
- **Platform:** permissions 038–050 (`trace.*`, `quality.*`), `trace.scan.write` added to the demo device key scopes, error codes for trace/QC gate/hold/duplicate guards, document prefixes `TEX`/`QCI`/`NCM`/`CAPA`, migration `Phase4TraceQuality` (`trace.*` 12 tables, `quality.*` 8 tables incl. partial unique consume index).
- **Screens:** Trace Control Tower, Trace Explorer, Scan Console, Serials & Packing, Decommission Register, Quality Inspections, NCM / CAPA, Quality Analytics (Phase 4 screenshots in `docs/screenshots/phase4-*.png`).

## Phase 5 capabilities

- **Sales (Order-to-Cash):** customer master with credit limits and payment terms, customer price lists with validity windows, quotations (`QTN-*`) with explicit or price-list resolved pricing, conversion to sales orders (`SO-*`) with credit control (advance customers must prepay; credit customers are held when exposure + order exceeds the limit with "Credit limit exceeded"), finance credit release with notes, delivery notes (`DN-*`) issuing remaining quantities FIFO from stock (COGS Dr 5100 / Cr 1300), sales invoices (`SINV-*`) with VAT 15% / WHT 1% defaults and AR posting (Dr 1200 / Dr 1450 / Cr 4100 / Cr 2200), customer receipts (`RCPT-*`) with automatic oldest-first or manual allocation, unallocated advances (Cr 2300), AR ageing buckets (0–30 / 31–60 / 61–90 / 90+), customer statements and complaint log (`CMP-*`) linked to orders, invoices and batches.
- **Fixed assets lite:** asset register (`FA-*`) from PO/GRN references with QR asset tags (`FA|assetNo|yyyymmdd|cost`), custodian/location assignment, monthly straight-line depreciation run (idempotent per asset/period, Dr 5300 / Cr 1590) and disposal with GL gain/loss posting (Dr 1000 / Dr 1590 / Cr 1500 / ±4950).
- **Reporting & dashboards:** materialised executive snapshot (`reporting.snapshots` JSONB) covering sales, receivables, procurement, inventory health, production yield, maintenance reliability, quality and trace KPIs; on-demand refresh endpoint and worker job every 5 minutes; operational report APIs for procurement spend/vendors/PR→PO/match exceptions, inventory valuation/low stock/expiring batches, production yield, maintenance reliability, quality Pareto, trace control tower and AR ageing.
- **Platform:** permissions 051–061 (`sales.*`, `finance.fixedasset.manage`, `reporting.read`, `reporting.refresh`), GL accounts 1200/1450/1500/1590/2200/2300/4100/4950/5300, tax rule `WHT1` 1%, document prefixes `QTN`/`SO`/`DN`/`SINV`/`RCPT`/`CMP`/`FA`/`DEP`, migration `Phase5OrderToCashFixedAssetsReporting` (`sales.*` 13 tables, `assets.*` 2 tables, `reporting.snapshots`).
- **Screens:** Customers & Pricing, Quotations & Orders, Deliveries & Invoices, Collections & AR, Fixed Assets, Executive Dashboard, Operational Reports (Phase 5 screenshots in `docs/screenshots/phase5-*.png`).

## Layout

```
src/Api            .NET 10 Minimal API host (health, OpenAPI/Scalar, OTLP/Prometheus, CLI: migrate | seed | openapi)
src/Worker         Background worker host (outbox, workflow escalation, audit verifier, PM scheduler, reporting refresh)
src/Composition    Root composition: DbContext + Redis + 12 modules + seeders
src/Shared         Shared kernel: DbContext, migrations, numbering, field encryption, seed runner, module contract
src/Modules/*      12 module class libraries (Iam, Workflow, Audit in Phase 1; Procurement, Inventory, Finance in Phase 2; Production, Maintenance in Phase 3; Quality, Trace in Phase 4; Sales, Reporting in Phase 5)
tests/Unit         xUnit + AwesomeAssertions
tests/Integration  xUnit + Testcontainers (PostgreSQL 16, Redis 7) + WebApplicationFactory
web/               React 19 + TypeScript + Vite 6 + Tailwind v4 SPA
deploy/            docker-compose.yml, NGINX config, observability configs
tools/scan-sim     Track & Trace device simulator (valid scans, duplicate / out-of-sequence injection)
scripts/           up · down · reset · seed · gen-api · test · verify-phase1.mjs
docs/              Phase evidence, coverage matrix and Phase 1 checklist
```

## Verification commands

```bash
dotnet test src/Santechture.sln -c Release
scripts/gen-api.sh    # exports artifacts/openapi.json and regenerates web/src/lib/api/schema.d.ts
(cd web && pnpm typecheck && pnpm build)

# Browser E2E (Playwright: auth, approvals, audit, phase2, phase3, phase4, phase5) — needs a freshly reset stack
scripts/reset.sh
(cd web && pnpm e2e)

# Merged line coverage from unit + integration test runs
dotnet test tests/Unit/Santechture.Tests.Unit.csproj -c Release --collect:"XPlat Code Coverage" --results-directory artifacts/coverage/unit
dotnet test tests/Integration/Santechture.Tests.Integration.csproj -c Release --collect:"XPlat Code Coverage" --results-directory artifacts/coverage/integration
node scripts/coverage-summary.mjs artifacts/coverage/unit artifacts/coverage/integration
```

## Configuration

Connection strings live in `src/Api/appsettings.json` for local runs and are overridden by environment variables in Compose
(`ConnectionStrings__Postgres`, `ConnectionStrings__Redis`). `scripts/up.sh` generates `deploy/.env` with random passwords when it does not exist; copy `.env.example` to `deploy/.env` to change them. Redis requires a password (`REDIS_PASSWORD`) and databases are not published to the host by default.

MFA TOTP secrets are encrypted at rest with AES-256-GCM using key material from `Security:EncryptionKey`; override it with `Security__EncryptionKey` outside local development.
