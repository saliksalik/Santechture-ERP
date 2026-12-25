# ADR 005 · Device access via scoped API keys

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

Field devices — MES postbacks, maintenance sensors, scan gateways — are not people. They cannot
do password + TOTP logins, yet they push safety-critical data (scan events, machine feedback)
into the system. The integration seam must be real enough that a production gateway could drop
in without application changes, and secure enough to fail closed.

## Options considered

1. **Shared service account with full permissions** — one leaked key compromises everything;
   no per-device attribution or revocation.
2. **Device login with long-lived refresh tokens** — workable but conflates human and device
   sessions in the same revocation machinery.
3. **Scoped API keys per device** — `X-Api-Key` plus `Idempotency-Key` on device endpoints;
   keys are shown once, stored hashed, scoped to a closed permission catalogue, expiring and
   rotatable. **(chosen)**

## Decision

Device access uses scoped API keys. The key is SHA-256-hashed at rest (plaintext shown exactly
once at creation). Scopes come from a closed catalogue — `mes.postback`, `maintenance.sensor`,
`trace.scan.write` — never a wildcard. Keys expire, can be rotated and rate limits are enforced
per key. `tools/scan-sim` authenticates through the same path a real scanner would, so the seam
is exercised, not documented-in-hope.

The authenticated key becomes the actor identity on audit events; a client-supplied device ID
is treated as a hint only — identity comes from the key, which is what closed the
device-ID-spoofing finding.

## Consequences

**What this forces in the codebase**

- `X-Api-Key` authentication handler with hashed-key lookup and scope checks.
- `Idempotency-Key` contract on device endpoints — a retried scan with the same key returns the
  original response instead of double-counting.
- `tools/scan-sim` (Python) posting the same payload shape as a field gateway.
- Audit events record the authenticated key identity (`apikey:…`), not a spoofable header.
- `Phase6HardeningTests` cover wildcard-scope rejection and key lifecycle.
- Rate limiting per key; failed-attempt throttling on device auth.

**Positive**

- Compromise blast radius is one device, one scope, for a bounded time.
- Attribution: every scan and postback is tied to an accountable key.

**Negative**

- Key provisioning/disabling is an operations task (documented in the runbook).
- Real PLC/hardware connectors are out of scope for v1.0 — the HTTP seam is the contract
  (TT-F-033 Partial).
