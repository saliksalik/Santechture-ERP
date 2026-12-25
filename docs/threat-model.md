# Santechture ERP · Threat Model (STRIDE)

Scope: v1.0 vertical slice — API + Worker + SPA behind nginx TLS, PostgreSQL, Redis, Compose
network, device endpoints. Audience: reviewer/interviewer. Evidence anchors: `Phase6HardeningTests`,
`AuthorizationOwnershipTests`, `ErpBusinessRuleTests`, CI security job (gitleaks, Trivy, ZAP
baseline, SBOM).

## Trust boundaries

1. **Internet → nginx** — TLS terminates here; the only published port.
2. **nginx → API** — internal Compose network.
3. **API → PostgreSQL/Redis** — credentials only, no host exposure.
4. **Field devices → API** — scoped API keys; no human sessions.
5. **Operator/administrator** — shell access is out of scope for app controls; documented as
   organisational risk (checkpoints + SIEM copy mitigate).

## STRIDE table

| # | Threat | Vector | Mitigation | Status |
|---|---|---|---|---|
| S1 | Spoofing a user | Stolen/guessed credentials | Argon2id, lockout, TOTP MFA, step-up, uniform login errors, session cap + revocation | Built (SEC-002/003/004) |
| S2 | Spoofing a device | Forged device ID header | Identity = authenticated API key, hashed at rest, closed scope catalogue, expiry | Fixed this phase (A-3) |
| S3 | Spoofing the UI contract | Drifted frontend types | Types generated from `/openapi`; typecheck gates the drift | Built (ADR 006) |
| T1 | Tampering with posted records | DBA edits a journal/ledger row | Append-only triggers, `finance.assert_balanced()`, hash-chained audit | Built (ADR 003) |
| T2 | Tampering with another user's document | Cross-user PR/PO actions | Server-side ownership checks (`RequestedBy != actor` → 403) | Fixed this phase (A-1/A-2) |
| T3 | Double-submit race | Two parallel submits | Advisory locks on PR/PO submit; idempotency keys on device endpoints; partial unique index `uq_unit_consumed_once` | Built |
| T4 | Session fixation/race | Reuse of rotated refresh token | Reuse detection, rotating HttpOnly cookie, advisory-locked session updates | Fixed this phase (V-8) |
| R1 | Repudiation of an approval | Actor denies action | Audit event per action with authenticated actor; hash chain prevents silent edits | Built (ADR 003) |
| I1 | Information disclosure via docs | `/openapi` browsed anonymously | API docs gated to authenticated admins | Fixed this phase (V-6) |
| I2 | Secrets in code/repo | Committed `.env`/keys | gitleaks in CI, `.env` gitignored, secret scan history job | Built |
| I3 | Enumeration of users | Distinct login errors | Uniform errors, no user-existence oracle | Built (SEC-065) |
| I4 | PII in logs | Logged payloads | Structured logs carry correlation IDs, no secrets; Vector → SIEM pipeline | Built (SEC-015) |
| D1 | Brute force / API flood | Password spray, device flood | Sliding-window rate limits; per-key device limits | Fixed this phase (V-10) |
| D2 | Infrastructure exposure | Observability ports on host | Ports unpublished; dev-ports overlay only | Fixed this phase (V-7) |
| D3 | Container breakout amplification | Root containers, floating images | Non-root images, pinned digests, Trivy in CI | Fixed this phase (V-9) |
| E1 | Privilege escalation via MFA bypass | Dev bypass codes in production path | Bypass codes removed entirely; step-up enforced | Fixed this phase (V-1) |
| E2 | Wildcard API-key scopes | Key minted with `*` | Closed scope catalogue; wildcard rejected, tested | Fixed this phase (V-5) |
| E3 | Duty-conflict privilege combo | User holds maker+checker | SoD pairs in permission catalogue; `DUTY_CONFLICT` rejection | Built (SEC-005) |
| E4 | Unauthorised workflow action | Guessing a task | Permission resolved per step; ownership checked per document | Built (ADR 008) |

## OWASP Top 10 (2021) mapping

| OWASP | Answer in this codebase | Evidence |
|---|---|---|
| A01 Broken Access Control | RBAC catalogue + SoD + per-document ownership + API-key scopes | `AuthorizationOwnershipTests`, `Iam` tests |
| A02 Cryptographic Failures | Argon2id, AES-256-GCM field encryption, SHA-256 chain, TLS edge | `Phase6HardeningTests` |
| A03 Injection | EF Core parameterisation everywhere; no string-built SQL | review + ZAP baseline |
| A04 Insecure Design | Threat model (this doc), ADRs, fail-closed gates | `docs/adr/` |
| A05 Security Misconfiguration | Secrets fail-closed, internal networks, non-root, pinned images | `deploy/docker-compose.yml` |
| A06 Vulnerable Components | NuGet audit + Trivy in CI; central package management | `ci.yml` security job |
| A07 Auth Failures | MFA + step-up, session cap, refresh rotation + reuse detection | `IamAuthTests`, `IamMfaTests` |
| A08 Integrity Failures | Append-only ledgers, balanced journals, hash chain | `ErpBusinessRuleTests`, `AuditChainTamperTests` |
| A09 Logging Failures | Correlation IDs, structured JSON, SIEM pipeline | `CorrelationIdMiddleware` |
| A10 SSRF | No server-side URL fetching beyond known internal services | review |

## Residual risks (documented, not hidden)

- **Superuser/database admin** can drop triggers — mitigations: checkpoints, SIEM copy,
  tamper-**evident** claim only (ADR 003).
- **Host-level controls** (EDR, CIS hardening, patch management, FIM) are organisational and out
  of app scope — SEC-019/020/021/071/072 recorded Out with rationale.
- **VA/PT engagement** (SEC-067) is an acceptance-stage deliverable, not claimed.
- **pgAudit** not installed (SEC-075 Out) — application audit covers app events.
- **At-rest encryption** relies on host volume encryption (SEC-012 Out) — documented.

## Findings history (this phase, all fixed)

V-1 MFA dev bypass removed · V-2 Redis `requirepass` · V-3 Postgres password required ·
V-4 seed CLI gated · V-5 API-key wildcard scopes closed · V-6 docs gated · V-7 obs ports
unpublished · V-8 session race advisory-locked · V-9 non-root pinned images · V-10 sliding-window
rate limits · V-12 correlation ID truncation · A-1/A-2 cross-user PR/PO actions blocked ·
A-3 device-ID spoofing fixed · plus double-submit locks and the workflow nested-transaction bug.
Regression tests: `Phase6HardeningTests`, `AuthorizationOwnershipTests`.
