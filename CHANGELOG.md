# Changelog

All notable changes to Santechture ERP are documented in this file.
Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.0.0] - 2026-12-25

First release — Phases 0–6 of the project guide (HICAP edition) complete. Phase 7
(deployment to a live HTTPS server) is the remaining planned work.

### Core platform

- .NET 10 modular monolith: 12 modules (IAM, Workflow, Audit, Procurement, Inventory, Sales,
  Production, Maintenance, Finance, Quality, Trace, Reporting) + Api + Worker + Composition.
- PostgreSQL 16 with twelve schemas, EF Core migrations, immutability triggers, append-only
  ledgers and balanced-journal enforcement.
- Redis 7 (session/security-gate cache, `requirepass` enforced).
- Docker Compose reference deployment: nginx TLS edge, health checks, internal-only networks,
  non-root images, one-command lifecycle (`scripts/up.sh`, `down.sh`, `reset.sh`, `seed.sh`).
- OpenTelemetry → Prometheus → Grafana; Vector → SIEM log pipeline.

### Identity & control spine (Phase 1)

- Argon2id passwords, RS256 JWT (15 min), rotating HttpOnly refresh cookie with reuse
  detection, TOTP MFA + step-up, session cap and server-side revocation.
- RBAC permission catalogue (`module.resource.action`) with segregation-of-duty conflict pairs.
- Generic maker-checker workflow engine (versioned definitions, conditional steps, delegation,
  escalation, reminders).
- Hash-chained tamper-evident audit log: advisory-locked append, `event_hash`/`prev_hash`,
  nightly checkpoints, `/api/v1/audit/verify`.

### ERP flows (Phases 2–5)

- Procure-to-pay: PR → approval → PO → GRN → three-way match → invoice → payment, landed cost,
  budget checks.
- Inventory: stock masters, batch/lot, FIFO/FEFO issues, transfers, cycle counts, append-only
  stock ledger.
- Production: multi-level BOM/routing, production orders, WIP postings, yield & scrap, MRP,
  MES-lite postback.
- Maintenance: asset hierarchy, PM schedules, corrective/breakdown/calibration work orders,
  RCA enforcement, MTBF/MTTR, CBM-lite thresholds.
- Order-to-cash: quotations, credit hold, deliveries, VAT/WHT invoices, receipts allocation,
  ageing, complaints.
- Finance: chart of accounts, journals with period locks, trial balance, budget vs actual,
  AP/AR subledgers, product costing and variance, fixed assets (depreciation, transfer,
  disposal gain/loss).
- Reporting: cross-module snapshots and dashboards.

### Track & trace (Phase 4)

- Chain-of-custody scan events across central store → kitting → dispatch → installation →
  testing & commissioning → acceptance → handover.
- Parent-child packing hierarchy, duplicate-scan rejection by partial unique index (409),
  MFA-protected overrides, stage reconciliation, QR/serial labels.
- Quality: inspections, sampling plans, dispositions, QC gates blocking WIP, NCM/CAPA.

### Security hardening (Phase 6)

- Removed MFA development bypass codes from code, UI and load scripts.
- Redis `requirepass`, PostgreSQL password mandatory, seed CLI gated behind a development flag.
- API keys: closed scope catalogue (no wildcards), SHA-256 hashed, shown once, expiring,
  per-key rate limits; scan identity comes from the key, not a spoofable header.
- Cross-user PR/PO actions blocked by server-side ownership checks.
- Double-submit races serialised with advisory locks; workflow engine reuses ambient
  transactions (nested-transaction 500 fixed).
- Sliding-window rate limiting; correlation-ID truncation; API docs gated to admins;
  observability ports unpublished; pinned non-root images; CI gitleaks + Trivy + Syft SBOM +
  ZAP baseline.
- Fixed 14 audit findings (V-1…V-14) and 3 authorization findings (A-1…A-3); regression
  suites `Phase6HardeningTests` and `AuthorizationOwnershipTests`.

### Release engineering (Phase 6)

- 361-row requirements baseline and coverage matrix generated from a single mapping script;
  CI enforces `--min-rows=361` and asserts the published totals (146 Built / 88 Partial /
  127 Out).
- ADRs 0001–0008, operations runbook with restore drill, STRIDE threat model, OSS inventory,
  load-test report, demo script and guide-vs-implementation reconciliation.

### Tests

- 52 integration tests (Testcontainers PostgreSQL 16 + Redis 7), 33 unit tests, Playwright
  E2E suites per phase, k6 smoke script.

## Unreleased (Phase 7)

- Live server deployment behind HTTPS, production secrets, host backup cron, CI/CD deploy job
  with rollback, go-live smoke checklist.
