# Phase 1 Evidence — Identity, Workflow & Audit

Date: 2026-12-21

This file records what Phase 1 delivers, where it lives, and the verification evidence.

## 1. Deliverables by step

| Step | Delivered | Key files |
|---|---|---|
| 1 — IAM schema & passwords | Users, roles, permissions, role_permissions, user_roles, sessions, refresh_tokens, mfa_secrets, api_keys, access_grants, password_history, sod_rules; Argon2id; policy; reuse; Redis lockout | `src/Modules/Iam/Entities/*`, `Security/*`, `Services/SessionService.cs` |
| 2 — Sessions & tokens | 15-min RS256 JWT (`sub`, `jti`, `sid`, `sexp`, `role`, `perm`), rotating HttpOnly refresh cookie, reuse detection, idle/absolute timeouts, max 3 concurrent sessions, Redis denylist, logout | `Security/AccessTokenIssuer.cs`, `Services/AuthService.cs`, `IamModule.cs` |
| 3 — MFA (TOTP) | Enroll (QR + provisioning URI), confirm, hashed single-use recovery codes, challenge login for privileged access, step-up token (`X-MFA-Token`) | `Services/MfaService.cs`, `Security/MfaChallengeStore.cs`, `Security/StepUpEndpointFilter.cs`, `web/src/components/MfaEnrollDialog.tsx`, `web/src/components/MfaDialog.tsx` |
| 4 — RBAC + SoD | Permission catalogue (14 keys), role/user admin APIs, time-bound access grants resolved into tokens, SoD conflict checks (`DUTY_CONFLICT`), maker-checker, disable revokes all sessions, password change | `Services/IamAdminService.cs`, `Services/SodService.cs`, `Seeding/IamSeedContributor.cs` |
| 5 — Workflow engine | Versioned JSON definitions, sequential/parallel/conditional steps, submit, approvals inbox, approve/reject/return/delegate, SLA escalation, outbox events | `src/Modules/Workflow/*` |
| 6 — Audit log | `audit.audit_events`, `audit.audit_checkpoints`, `audit.outbox_messages`; `audit.append_event(jsonb)` (advisory xact lock + SHA-256 chain); forbid UPDATE/DELETE/TRUNCATE trigger; EF SaveChanges interceptor; verify + nightly checkpoint | `src/Modules/Audit/*`, `src/Shared/Migrations/20261218182615_AuditLogSchema.cs` |
| 7 — Document numbering | Gap-free per type/year via `INSERT … ON CONFLICT … RETURNING` row lock | `src/Shared/Numbering/DocumentNumberService.cs` |
| 8 — Screens | Login + MFA, Users, Roles & Permissions, Workflow Definitions, Approvals Inbox, Sessions Monitor, Audit Explorer; auth context, permission gate, step-up dialog | `web/src/pages/*`, `web/src/lib/auth/*`, `web/src/components/*` |
| Worker | Outbox dispatcher (5s), workflow escalation (15m), audit verifier + checkpoint (24h) | `src/Worker/ScheduledWorker.cs` |
| Refactor | `Santechture.Composition` owns DbContext + Redis + all module registrations; `Api` and `Worker` share it | `src/Composition/SantechtureComposition.cs` |

## 2. API surface (all new endpoints in OpenAPI)

| Endpoint | Auth | Permission / rule |
|---|---|---|
| `POST /api/v1/auth/login` | anonymous | generic error; MFA challenge for MFA-enabled users |
| `POST /api/v1/auth/mfa/verify` | anonymous | challenge token single-use, max 5 attempts |
| `POST /api/v1/auth/refresh` | cookie | rotation + reuse detection |
| `POST /api/v1/auth/logout`, `POST /api/v1/auth/change-password` | bearer | session |
| `POST /api/v1/auth/mfa/enroll`, `/confirm`, `/step-up` | bearer | session |
| `GET /api/v1/sessions`, `DELETE /api/v1/sessions/{id}` | bearer | `iam.session.read`, `iam.session.revoke` |
| `GET /api/v1/permissions`, `GET/POST /api/v1/roles`, `PUT /api/v1/roles/{id}/permissions` | bearer | `iam.role.manage` (+ step-up on writes) |
| `GET/POST /api/v1/users`, `PATCH /api/v1/users/{id}`, `POST /api/v1/users/{id}/roles` | bearer | `iam.user.manage` (+ step-up on PATCH/roles) |
| `GET/POST /api/v1/workflow-definitions` | bearer | `workflow.definition.manage` |
| `POST /api/v1/workflow-instances`, `GET /api/v1/workflow-instances/{id}` | bearer | `workflow.task.read` |
| `GET /api/v1/approvals`, `POST /api/v1/approvals/{id}/approve|reject|return|delegate` | bearer | `workflow.task.read`, `workflow.task.act` (+ eligibility, maker-checker) |
| `GET /api/v1/audit/events`, `POST /api/v1/audit/verify` | bearer | `audit.read`, `audit.verify` |

## 3. Automated tests

Commands run locally on 2026-12-21:

```text
dotnet restore src/Santechture.sln --locked-mode               -> exit 0
dotnet build src/Santechture.sln -c Release                    -> 0 warnings, 0 errors
tests/Unit (Release)                                           -> 33 passed, 0 failed
tests/Integration (Release, Testcontainers PG16 + Redis 7)     -> 32 passed, 0 failed
web: pnpm typecheck && pnpm build                              -> exit 0 (bundle 135.7 kB gzip)
web: pnpm e2e (Playwright chromium, fresh stack)               -> 4 passed, 0 failed (31.4s)
OpenAPI export + schema regeneration                           -> exit 0, schema hash stable across runs
```

Integration coverage includes:

- MFA enrollment, encrypted secret at rest, hashed recovery codes, challenge single-use, attempt lockout (429), step-up gating.
- RBAC: permission catalogue, step-up requirement, unknown permission, duplicate role, SoD on role creation and assignment and role update, user create/disable/enable, change password with reuse rejection, disable revokes sessions.
- Time-bound access grants unioned into permissions only while `valid_from <= now < valid_to`.
- Workflow: seeded sample definition, submit/approve, maker-checker `DUTY_CONFLICT`, conditional routing, parallel steps, reject/return reason rules, sibling cancellation, versioning, delegation valid/expired, escalation job idempotency, outbox events, numbering concurrency/gap-free.
- Audit: interceptor before/after + actor + role + correlation; filtering; append-only trigger rejects UPDATE/DELETE/TRUNCATE with SQLSTATE 42501; tamper test fails at exact event with `hash mismatch` and `chain link broken`, then restores and verifies green; nightly checkpoint row; secrets (`passwordHash`) absent from audit payloads; permission gates.
- Document numbering: 12 parallel calls produce unique contiguous numbers.

### Playwright browser E2E (`web/e2e`)

Fresh stack (down -v → up → seed), then `cd web && pnpm e2e`:

- `auth.spec.ts` — wrong password shows generic error; admin signs in, enrolls TOTP through the QR dialog, sees 8 recovery codes; reviews Workflow Definitions and Sessions Monitor; creates `Finance Approver` role with two permissions through the step-up dialog; creates the second user; signs out and back in through the MFA challenge.
- `approvals.spec.ts` — second user changes the forced password, submits two requests, gets maker-checker error when approving own request; admin approves one request and rejects the other with a reason from the Approvals Inbox.
- `audit.spec.ts` — filters `role.created` events, opens the before/after detail, resets filters and clicks **Verify chain** → green verified banner.

Screenshots written by the specs: `docs/screenshots/{dashboard,login-mfa,approvals-inbox,audit-verified}.png`.

### Merged line coverage (unit + integration)

`node scripts/coverage-summary.mjs artifacts/coverage/unit artifacts/coverage/integration`:

| Assembly | Lines covered | Lines valid | Line coverage |
|---|---:|---:|---:|
| Santechture.Modules.Iam | 1202 | 1248 | 96.3% |
| Santechture.Modules.Workflow | 485 | 510 | 95.1% |
| Santechture.Modules.Audit | 333 | 368 | 90.5% |
| Santechture.Shared | 4136 | 4225 | 97.9% |
| Santechture.Api | 190 | 341 | 55.7% |
| Santechture.Composition | 34 | 34 | 100.0% |
| Other module stubs (`Trace`, etc.) | 2 each | 2 each | 100.0% |
| **Overall merged** | **6398** | **6744** | **94.9%** |

Phase 1 domain modules (Iam + Workflow + Audit): 2020 / 2126 = 95.0%. Targets: domain ≥ 70%, Workflow/Audit ≥ 85% — met.

## 4. Live stack verification

### Upgrade run (existing data volume)

- `docker compose up -d --build --wait`: api, worker, nginx and all observability containers healthy.
- Upgrade applied `Phase1WorkflowAudit` and `AuditLogSchema` migrations automatically; seed added 4 SoD-compatible permissions (14 total), 3 SoD rules and the `sample-document` workflow definition.
- Worker log: `Outbox dispatcher processed 3 message(s)`; outbox rows `workflow.instance.submitted`, `workflow.task.approved`, `workflow.instance.approved` all `processed`.
- `scripts/verify-phase1.mjs` run against `https://localhost`:

```text
OK  frontend served by nginx with built assets
OK  admin enrolled TOTP and received hashed recovery codes
OK  admin obtained short-lived step-up token
OK  admin created role Finance Approver with 2 permissions
OK  separation-of-duties rejected conflicting pair with DUTY_CONFLICT
OK  admin created user approver@santechture.local with role Finance Approver
OK  submitted sample document WF-2026-000001
OK  second user changed password and signed in again
OK  maker-checker blocked creator self-approval
OK  second user approved the request from Approvals Inbox
OK  audit chain verified: 27 events, head 748c7fb8eb9f1e78...
OK  admin revoked approver session and next request returned 401
OK  admin login requires and passes TOTP challenge
```

### Fresh-stack run (volumes removed)

- `docker compose down -v` → `docker compose up -d --wait` → `seed --profile demo`: all containers healthy from empty volumes, all migrations applied from scratch.
- Playwright E2E: 4 tests passed (31.4s), screenshots refreshed.
- Database after E2E: 66 audit events; workflow instances `WF-2026-000001` approved and `WF-2026-000002` rejected; 5 outbox rows all `processed`; 1 audit checkpoint; users `admin@santechture.local` and `approver@santechture.local`.
- Verify chain endpoint on the fresh stack shows the green verified banner in `audit.spec.ts`; the database holds 66 audit events after the E2E run.
- GitHub Actions CI on the pushed `main` branch (run `50802243935`): API build/unit/integration/coverage/OpenAPI, Web typecheck/contract/build, E2E fresh stack + Playwright and Docker images jobs all passed. The E2E job runs on a fresh GitHub-hosted runner, verifying the clean-clone flow.

## 5. Requirement coverage matrix (Phase 1 anchors)

| Anchor | Requirement | Status | Evidence |
|---|---|---|---|
| SEC-002/004/005 | Login, password hardening, lockout | Built | `IamPhase1Step1Tests`, `IamAuthTests`, `IamAdminTests.User_lifecycle...` |
| SEC-051–065 | Sessions, refresh rotation, revocation, idle/absolute timeout | Built | `IamAuthTests` (rotation, reuse, logout, timeouts, max concurrent, force logout) |
| SEC-Add MFA | TOTP, recovery codes, step-up | Built | `IamMfaTests`, `IamAdminTests` step-up checks, `auth.spec.ts`, `verify-phase1.mjs` |
| ERP-F-002/003/005 | Permission catalogue, SoD, maker-checker | Built | `IamAdminTests`, `WorkflowTests`, `IamMfaTests.Non_privileged...`, `approvals.spec.ts` |
| Workflow | Versioned definitions, parallel/conditional, SLA, delegation, escalation, outbox | Built | `WorkflowTests`, `Phase1DomainTests`, worker outbox log, `approvals.spec.ts` |
| Audit | Hash chain, append-only trigger, tamper detection, verify, checkpoint | Built | `AuditTests`, worker `Audit chain check finished` log, `audit.spec.ts` |
| Numbering | Gap-free per type/year | Built | `DocumentNumberTests`, `WF-2026-000001`/`000002` |

## 6. Screenshots

| Screen | File |
|---|---|
| Dashboard | ![Dashboard](screenshots/dashboard.png) |
| Login + MFA challenge | ![Login MFA](screenshots/login-mfa.png) |
| Approvals Inbox | ![Approvals](screenshots/approvals-inbox.png) |
| Audit Explorer — chain verified | ![Audit verified](screenshots/audit-verified.png) |

## 7. Notes and open items

- GitHub Actions CI on `main` passed (run `50802243935`: API, Web, E2E and Images jobs). The E2E job validated a fresh checkout (`bash scripts/up.sh` + Playwright).
- Coverage is measured and reported by `scripts/coverage-summary.mjs`; it is not a hard CI gate.
- After the E2E run, `admin@santechture.local` has MFA enabled and requires a TOTP code. Run `scripts/reset.sh` to return to the fresh seeded state before re-running `pnpm e2e` or the demo script.
- Code was committed and pushed to GitHub: `main` and `feature/phase-1` (no git tag created).
