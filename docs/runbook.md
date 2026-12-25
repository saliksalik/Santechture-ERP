# Santechture ERP · Operations Runbook

Reference deployment: single Docker host, Docker Compose. Companion to
`deploy/docker-compose.yml` and `ADR 007`.

## 1. Architecture at a glance

| Service | Role | Exposed to host |
|---|---|---|
| `postgres` | PostgreSQL 16, 12 schemas, immutability triggers | internal only |
| `redis` | Session/cache store, `requirepass` enforced | internal only |
| `migrate` | EF Core migrations, runs once at startup | — |
| `api` | .NET 10 Web API | via nginx 443 only |
| `worker` | Outbox dispatcher, PM/CBM/alert jobs | internal only |
| `nginx` | TLS edge, security headers, static SPA | 443 |
| `otel-collector` | OpenTelemetry aggregation | internal only |
| `prometheus` | Metrics scrape | internal only |
| `grafana` | Dashboards | internal only |
| `vector` | JSON logs → SIEM pipeline | internal only |
| `scan-sim` | Device-side simulator (dev/demo) | internal only |

Observability ports are deliberately unpublished to the host. To reach Grafana or Prometheus in
development, use the dev overlay `deploy/docker-compose.dev-ports.yml` (never in production).

## 2. Cold start

```bash
cp .env.example deploy/.env      # then set every secret; defaults are rejected on purpose
./scripts/up.sh                  # build images, run migrations, deterministic seed, health checks
```

Verify:

```bash
docker compose -f deploy/docker-compose.yml ps          # all healthy
curl -k https://localhost/health                         # API healthy behind TLS
node scripts/verify-phase1.mjs                           # smoke-check the seeded state
```

## 3. Backups

```bash
./scripts/backup.sh              # pg_dump custom format → /backups inside the postgres volume
BACKUP_KEEP=14 ./scripts/backup.sh   # rotate to keep 14
```

- Format: `pg_dump --format=custom --no-owner --no-privileges`, named `santechture-<UTC>.dump`.
- The script refuses to keep a dump under 1 KiB and prints size + TOC entry count.
- Retention: newest N kept in the `/backups` volume (default 7).
- The `/backups` volume is a named Docker volume — copy dumps off-host regularly
  (`docker compose cp`) or mount it to host storage. Off-host copies are an operations
  discipline documented here, not automated.

## 4. Restore (drill + real)

Drill (restores into a scratch database, verifies, drops it — does not touch live):

```bash
./scripts/restore-drill.sh [santechture-<stamp>.dump]
```

The drill verifies: restored row counts equal live row counts across migrations, users,
journals, journal lines, stock ledger, POs, production orders, inspections, trace units, sales
orders, fixed assets and reporting snapshots — **and** the restored journal balances
(`SUM(debit) - SUM(credit) = 0`).

Real restore:

```bash
docker compose -f deploy/docker-compose.yml exec -T postgres sh -c \
  'dropdb -U santechture --if-exists santechture && createdb -U santechture santechture'
docker compose -f deploy/docker-compose.yml exec -T postgres pg_restore \
  -U santechture -d santechture --no-owner --no-privileges --exit-on-error /backups/<file>.dump
```

After any restore: run `/api/v1/audit/verify` and confirm the chain head matches the latest
`audit_checkpoints` row recorded before the failure.

## 5. Incident playbooks

### 5.1 API 500s / crash loop

1. `docker compose logs --tail=200 api` and `docker compose logs worker`.
2. Check Postgres/Redis health: `docker compose ps` — both must be healthy.
3. Correlation ID is in every response; search logs for it
   (`grep <correlation-id> <log>` or the SIEM copy via Vector).
4. If migrations are implicated: check `migrate` service logs; never hand-edit schemas.
5. Rollback path: redeploy the previous image digest; ledgers are append-only so no data loss
   from a bad deploy — at worst, no new postings.

### 5.2 Suspected audit-chain tampering

1. `GET /api/v1/audit/verify` — it reports the first broken event.
2. Compare the chain head against `audit_checkpoints`; pull the SIEM copy (Vector) and compare
   hashes.
3. Contain: take the API out of rotation (down), snapshot the database read-only.
4. Never edit `audit.audit_events` — investigate, then restore from the last good backup if
   required.

### 5.3 Duplicate-scan storm (device flooding)

1. Check `TRACE_DUPLICATE_SCAN` rate in Grafana / logs.
2. Duplicates are rejected by unique index — confirm 409s, not 500s.
3. Identify the offending API key from audit events; rotate or disable it in IAM.
4. Rate limits are per key; if a legitimate device bursts, re-provision with a new key rather
   than widening limits.

### 5.4 Redis down / session loss

1. API degrades to fail-closed on session gates; restart Redis, `requirepass` from `deploy/.env`.
2. Verify auth flows return; sessions are invalidated server-side on password change anyway.
3. If Redis data loss occurs: users re-login; the security-gate cache rebuilds automatically.

### 5.5 Postgres disk growth (append-only tables)

1. Check `pg_database_size` trend in Grafana.
2. Ledger/audit tables are partitioned by month (guide §08) — verify partition maintenance ran.
3. Run `scripts/backup.sh` immediately; expand volume; never run `DELETE` against
   `audit.audit_events`, `inventory.stock_ledger` or `finance.journal_line` (triggers reject it
   anyway).

## 6. Security operations

- All secrets live in `deploy/.env` (gitignored). Rotating: update `.env`, restart the affected
  service, revoke the old value everywhere it was referenced.
- Device API keys: shown once at creation, SHA-256 hashed at rest, scoped, expiring. Disable
  compromised keys immediately in IAM.
- API docs (`/openapi`, `/scalar`) are gated to authenticated administrators.
- Seed CLI is gated behind an environment flag and is development-only.

## 7. Restore drill log

| Date | Backup | Restore time | Verification |
|---|---|---|---|
| 2026-12-25 | santechture-20261225T051802Z.dump (274,640 bytes · 601 TOC entries) | 4,515 ms | row counts match live across 12 tables · journals balanced (sum = 0) |

Drills are re-run before every release tag; the log row is updated in the same commit.
