function Norm([string]$value) { return ($value -replace "`r`n", "`n") }
$path = 'docs/audit-skills.md'
$raw = [IO.File]::ReadAllText($path)
$crlf = $raw.Contains("`r`n")
$text = Norm $raw
function ReplaceOne([string]$text, [string]$old, [string]$new) {
    $old = Norm $old; $new = Norm $new
    $idx = $text.IndexOf($old)
    if ($idx -lt 0) { throw "not found: $($old.Substring(0, [Math]::Min(70, $old.Length)))" }
    if ($text.IndexOf($old, $idx + 1) -ge 0) { throw "not unique: $($old.Substring(0, [Math]::Min(70, $old.Length)))" }
    return $text.Substring(0, $idx) + $new + $text.Substring($idx + $old.Length)
}
$text = ReplaceOne $text @'
- **Concurrency / locking:** baseline grep found no `RowVersion`/`xmin`/`FOR UPDATE`; `StockService.IssueAsync` reads FIFO layers before opening its transaction; transfers/counts, sales deliveries/invoices, production material issue, receipt allocations, trace duplicate-scan check-then-insert, and document numbering are candidate race points. Note `core.document_sequence` uses atomic `INSERT … ON CONFLICT`, audit append uses `pg_advisory_xact_lock`, reporting snapshot uses atomic upsert.
'@ @'
- **Concurrency / locking:** no `RowVersion`/`xmin`/`FOR UPDATE`; cross-aggregate writes use PostgreSQL transaction-scoped advisory locks (`DbLocks` + owned transactions + sorted lock order) for stock receive/issue/status/transfers/cycle counts/landed cost, sales quotations/delivery/invoice/receipt, production orders, GRN/returns, payment proposals, fixed-asset runs/disposals and trace scans (unique idempotency violation mapped via `DbErrors`). `core.document_sequence` uses atomic `INSERT … ON CONFLICT`, audit append uses `pg_advisory_xact_lock`, reporting snapshot uses atomic upsert. Still audit new service code for check-then-write paths without a lock.
'@
$text = ReplaceOne $text @'
- **Maintenance sensor endpoint:** `POST /api/v1/maintenance/sensor-readings` is `AllowAnonymous()` with `X-Api-Key` validated in `MaintenanceService`; check key scope, validation, replay/duplicate handling, and that the `scans` rate-limit policy does not apply to it.
'@ @'
- **Telemetry ingest endpoints:** `POST /api/v1/maintenance/sensor-readings` and `POST /api/v1/mes/postback` are `AllowAnonymous()` with `X-Api-Key` scope checks inside the service, per-IP `device` rate limit, `RecordedAt` validation window (`now-30d .. now+5m`), exact-payload replay dedupe under advisory locks, and a 30-minute open sensor work-order cooldown.
'@
$text = ReplaceOne $text @'
- **Print/export:** `web/src/lib/printPurchaseOrder.ts` builds HTML from order fields via string interpolation and injects `<script>window.onload = () => window.print();</script>` into a popup — check escaping/XSS and CSP behavior.
'@ @'
- **Print/export:** `web/src/lib/printPurchaseOrder.ts` interpolates HTML-escaped values (no inline script; calls `win.print()` from the opener) — still verify any new print template escapes all user/vendor-supplied text and respects CSP.
'@
$text = ReplaceOne $text @'
- **Lists/performance:** audit events and stock ledger are paged; most other list endpoints return full collections; reporting raw SQL and JSONB snapshot refresh can be heavy; high-growth tables: `audit.audit_events`, `inventory.stock_ledger_entries`, `trace.trace_scan_events`, `sales.*`.
'@ @'
- **Lists/performance:** audit events and stock ledger are paged; other list endpoints carry hard `Take` caps (master data 500, transactions 200, stock groups 2,000, reports 2,000–5,000) and quality/AR ageing/control-tower analytics aggregate in SQL; still watch unbounded report computations and JSONB snapshot refresh on high-growth tables: `audit.audit_events`, `inventory.stock_ledger_entries`, `trace.trace_scan_events`, `sales.*`.
'@
$text = ReplaceOne $text @'
- **Migrations:** EF migrations live in `src/Shared/Migrations` (8 migrations) and run automatically at API startup; indexes are created non-concurrently; triggers/functions are raw SQL in migrations (`AuditLogSchema`, Phase 2 stock trigger).
'@ @'
- **Migrations:** EF migrations live in `src/Shared/Migrations` (8 migrations); API auto-migrates unless `Database:MigrateOnStartup=false`, and Compose runs a one-shot `migrate` service (`dotnet Santechture.Api.dll migrate`) before `api`/`worker`; indexes are created non-concurrently; triggers/functions are raw SQL in migrations (`AuditLogSchema`, Phase 2 stock trigger).
'@
$text = ReplaceOne $text @'
- AuthN: Argon2id passwords, lockout/history policy, 15-min RS256 JWT, rotating refresh cookie (`HttpOnly`, `SameSite=Strict`, `Path=/api/v1/auth`), Redis session denylist + idle/absolute/max-concurrent sessions, TOTP MFA + step-up token (`RequireStepUp`), device API keys (`serp_<hex>`, SHA-256 stored, scoped, revocable in `iam.api_keys`).
'@ @'
- AuthN: Argon2id passwords, lockout/history policy, 15-min RS256 JWT (PEM/path key; production fails fast without key), rotating refresh cookie (`HttpOnly`, `SameSite=Strict`, `Path=/api/v1/auth`), Redis session denylist + idle/absolute/max-concurrent sessions, `UserSecurityGateMiddleware` enforcing forced password change and privileged MFA enrolment from DB per request, session revocation on password/role changes, TOTP MFA + step-up token (`RequireStepUp`), device API keys (`serp_<hex>`, SHA-256 stored, scoped, revocable in `iam.api_keys`).
'@
$text = ReplaceOne $text @'
- AuthZ: `RequirePermission` / `RequireAnyPermission` endpoint filters (`src/Shared/Security/RequirePermissionFilter.cs`), group `.RequireAuthorization()`, seeded permissions 1–61 (`src/Modules/Iam/Seeding/IamSeedContributor.cs`), 5 seeded SoD rules checked at role assignment/grant (`SodService`, `IamAdminService`), step-up on role/user admin and trace overrides.
'@ @'
- AuthZ: `RequirePermission` / `RequireAnyPermission` endpoint filters (`src/Shared/Security/RequirePermissionFilter.cs`), group `.RequireAuthorization()`, seeded permissions 1–61 (`src/Modules/Iam/Seeding/IamSeedContributor.cs`), 5 seeded SoD rules checked at role assignment/grant (`SodService`, `IamAdminService`), step-up on role/user admin and trace override requests; trace overrides are pending until the nominated second approver calls `POST /api/v1/trace/overrides/{id}/approve` (requester self-approval yields `DUTY_CONFLICT`).
'@
$text = ReplaceOne $text @'
- API keys: scope verification (`RequireScopeAsync`), revoked/expired keys rejected, key not logged, scans rate-limit partition vs arbitrary key header.
'@ @'
- API keys: scope verification (`RequireScopeAsync`), revoked/expired keys rejected, key not logged; rate limits partition by trusted client IP (`auth`, `scans`, `device`) rather than attacker-controlled key headers.
'@
$text = ReplaceOne $text @'
- Rate limiting: `auth` policy on login/refresh/MFA verify/step-up; `scans` on trace scans + batch; coverage of maintenance sensor endpoint; body cap; CORS allow-list default deny.
'@ @'
- Rate limiting: `auth` on login/refresh/MFA verify/step-up; `scans` on trace scans + batch; `device` on MES postback + maintenance sensor readings; all keyed by trusted client IP (`ForwardedHeaders.KnownNetworks`, `ForwardLimit=1`, NGINX `X-Forwarded-For $remote_addr`); body cap; CORS allow-list default deny.
'@
if ($crlf) { $text = $text -replace "`n", "`r`n" }
[IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
Write-Output 'audit-skills updated'
