# Phase 1 To-Do List — Identity, Workflow & Audit (Week 1)

**Simple goal:** Build the "trust spine" first. After this phase, nothing in the system happens without knowing **who** did it, **whether they were allowed**, and leaving a record that **cannot be quietly changed**.

Phase 1 has three engines: **Login & Permissions (IAM)** + **Approval Engine (Workflow)** + **Tamper-proof Audit Log**.

---

## 0. Before you start (Phase 0 must already be running)

Phase 1 plugs into the Phase 0 skeleton. Do not start Phase 1 until these exist:

- [x] Solution skeleton: `Api`, `Worker`, `Shared` + module projects (warnings as errors, central package versions)
- [x] `docker compose up` runs the stack: PostgreSQL 16, Redis 7, API, Worker, NGINX (TLS edge), observability services
- [x] API has `/health/live`, `/health/ready` (checks Postgres + Redis), `/metrics`, JSON logs, correlation IDs
- [x] One database with 12 schemas + working seed runner (demo company, admin user)
- [ ] GitHub Actions CI is green (build, unit, integration, web build, Playwright E2E) — workflow updated with coverage + E2E job; local equivalents pass; not yet run on GitHub
- [x] React web shell: sidebar, topbar, routing + generated API client (`pnpm gen-api`)
- [x] Dev scripts: `up`, `down`, `seed`, `reset`, `gen-api`, `test`

---

## 1. User & Login Tables (IAM schema)

- [x] Create tables: `users`, `roles`, `permissions`, `role_permissions`, `user_roles`, `sessions`, `refresh_tokens`, `mfa_secrets`, `api_keys`, `access_grants` (+ `password_history`)
- [x] Hash passwords with **Argon2id** (never store plain passwords)
- [x] Password rules: minimum length, complexity, expiry, no reuse of old passwords
- [x] Login error message is **generic** ("wrong credentials") — enforced by `POST /api/v1/auth/login`
- [x] Lockout counter in Redis after too many wrong attempts
- [x] Time-bound access grants (`valid_from` / `valid_to`) — enforced in token permissions and covered by tests

## 2. Sessions & Tokens

- [x] Short access token: **JWT RS256, 15 minutes**, contains permissions, session id (`sid`), token id (`jti`)
- [x] Refresh token: stored as HttpOnly cookie, **rotated on every use**
- [x] If an old refresh token is re-used → kill the whole session (reuse detection)
- [x] Idle timeout and absolute timeout
- [x] Max concurrent sessions per user
- [x] Revocation list in Redis (so logout / admin action works instantly)
- [x] Admin can **force logout** a user
- [x] Disabling a user immediately cancels their refresh tokens and sessions (`SessionService.RevokeAllForUserAsync`; wired to the users screen in Step 4)

## 3. MFA — Authenticator App (TOTP)

- [x] Enroll: show QR code (provisioning URI) → user scans in Google/Microsoft Authenticator (`MfaEnrollDialog`)
- [x] Verify 6-digit code at login — **always for privileged roles** (admin, finance manager, etc.)
- [x] Store hashed recovery codes
- [x] Short-lived **step-up token** (`X-MFA-Token`) required for sensitive actions: role changes, role grants, disabling users
- [x] UI: `MfaDialog` — 6-digit code popup with remaining-attempts counter and lockout message

## 4. Permissions & Separation of Duties (RBAC + SoD)

- [x] Permission catalogue with names like `module.resource.action` (e.g., `iam.user.manage`)
- [x] Every endpoint checks its permission key (policy-based)
- [x] **SoD rule:** the person who created a document cannot approve it
- [x] **SoD rule:** conflicting role pairs (e.g., create vendor + approve payment) are rejected when assigning
- [x] Return error `DUTY_CONFLICT` (403) when a rule is broken
- [x] Frontend `PermissionGate` hides/disables buttons the user is not allowed to use

## 5. Workflow Engine (Maker–Checker)

- [x] Tables: `workflow_definitions`, `workflow_instances`, `workflow_tasks`, `workflow_delegations` (history via audit log + outbox events)
- [x] Definitions stored as **versioned JSON steps**:
  - [x] Sequential steps
  - [x] Parallel steps
  - [x] Conditional steps (by amount, cost centre, quantity)
- [x] Tasks have assignee + due date (SLA), delegations with expiry, escalation timers
- [x] Worker job: outbox dispatcher + SLA escalation (emits `workflow.task.escalated`)
- [x] API: start, approve, reject, return, delegate
- [x] Write an outbox event on every step (for notifications/history)

## 6. Hash-Chained Audit Log

- [x] Tables: `audit_events`, `audit_checkpoints`
- [x] EF Core interceptor captures before/after state, actor, role, IP, user agent, correlation ID
- [x] Appends are serialized with a PostgreSQL advisory lock (no two writers can break the chain)
- [x] `event_hash = SHA-256(prev_hash + canonical JSON of event)`
- [x] Trigger blocks UPDATE and DELETE (and TRUNCATE) → log is **append-only**
- [x] Verification endpoint: `POST /api/v1/audit/verify`
- [x] Nightly worker job runs the verifier and writes a checkpoint
- [x] No hand-written audit inserts in controllers — EF interceptor + `AuditService` writer only

## 7. Gap-Free Document Numbering

- [x] Sequences per document type and year using row locks: `PR-2027-000001`, `PO-…`, `GRN-…`, `INV-…`, `MO-…`, `WO-…`, `JE-…`, `WF-…`

## 8. Screens to Build (Frontend)

- [x] **01 · Login + MFA** — email/password → TOTP step for privileged roles, generic error, lockout message
- [x] **Users** — list, create, disable, assign roles (with SoD check)
- [x] **Roles & Permissions** — role admin screen + permission matrix
- [x] **Workflow Definitions Monitor** — view/version approval definitions
- [x] **Approvals Inbox** — tasks with SLA timers, approve/reject with reason, delegate, full history
- [x] **Sessions Monitor** — active sessions, force logout
- [x] **Audit Explorer** — filter by user/action/entity/date, before/after diff, **"Verify chain"** button

## 9. Tests (evidence, not decoration)

- [x] Unit tests: SoD rule/catalogue invariants, workflow routing conditions, MFA/permission policy, field encryption (hash chain hashing verified by the integration tamper test)
- [x] Integration tests (real PostgreSQL + triggers via Testcontainers):
  - [x] Schema constraints and append-only trigger (UPDATE, DELETE, TRUNCATE rejected)
  - [x] **Tamper test** — edit one audit row → verifier fails at that exact event (hash mismatch + chain link broken), then restored
  - [x] Refresh token rotation + reuse detection → old session revoked
  - [x] Revoked session → next request returns 401
  - [x] Creator approving own document → `DUTY_CONFLICT`
  - [x] MFA enroll/confirm/challenge/recovery/step-up, RBAC/SoD admin, workflow routing/delegation/escalation/outbox, document numbering concurrency, time-bound access grants
- [x] E2E (Playwright): `auth.spec.ts`, `approvals.spec.ts`, `audit.spec.ts` — 4 tests passed on a freshly reset stack; screenshots in `docs/screenshots/`
- [x] Coverage ≥ 70% domain; ≥ 85% for Trace / Workflow / Audit modules — measured with `scripts/coverage-summary.mjs`: overall 94.9% merged, Iam 96.3%, Workflow 95.1%, Audit 90.5%

## 10. Definition of Done (must be true for Phase 1)

- [x] Every new endpoint appears in OpenAPI and is protected by a permission key (public auth endpoints excepted by design)
- [x] TypeScript client regenerated (`pnpm gen-api`)
- [x] EF Core migration added + idempotent seed extended (demo users, roles, permissions, SoD rules, sample workflow, admin)
- [x] Every state change emits an audit event through the interceptor (plus explicit auth/MFA events via `AuditService`)
- [x] Coverage-matrix rows for Phase 1 requirements updated (see `docs/phase-1-evidence.md`)
- [x] Demo script updated, screenshots refreshed, fresh-stack `docker compose up` passes, tag `p1` — `scripts/verify-phase1.mjs` + Playwright passed; code pushed to `main` with tag `p1`
- [ ] CI is green — workflow updated (coverage summary + Playwright E2E job); local equivalents pass, not yet run on GitHub

## 11. End-of-Phase Demo (Exit Test)

Verified end-to-end against the live NGINX edge with `scripts/verify-phase1.mjs` and Playwright (`web/e2e`, 4 tests passed on a fresh stack):

1. [x] Admin signs in → enrolls TOTP (scans QR with authenticator app)
2. [x] Admin creates a role with two permissions
3. [x] Admin assigns that role to a second user
4. [x] A sample document is submitted into the workflow
5. [x] Second user approves it from **Approvals Inbox**
6. [x] **Audit Explorer** shows the full chain with a green **"verified"** badge
7. [x] Admin revokes the second user's session → their next request fails with **401**

---

## Quick Reference

- **Time budget:** ~1 week (part of the 9-week, 8-phase plan)
- **Phase 1 requirement anchors (from the guide):** Identity `SEC-002/004/005`, Sessions `SEC-051–065`, Authorization `ERP-F-002/003/005`, Workflow `ERP-F-005`, Audit `SEC-079/080`
  - Note: the guide's requirement-ID mapping has a few inconsistencies (flagged in the full analysis) — confirm IDs against the real requirements baseline / `docs/coverage-matrix.csv` when you update the matrix.
- **Not in Phase 1:** procurement, inventory, sales, production, finance, trace, quality screens — those start in Phases 2–5.
- **Your PC is ready:** .NET SDK 10.0.405, Docker Desktop (engine running), pnpm 9.15.9, Node v24.19.0, Python 3.12.10, Playwright Chromium, k6, Git.
- **Libraries install themselves** with the project: `dotnet restore` (NuGet) and `pnpm install` (web).
