# Santechture ERP · Load Test Report (v1.0.0)

Honest smoke-load evidence, not a capacity claim. The stack is a single Docker host; the target
numbers are the guide's demo-scale thresholds (p95 < 300 ms, error rate < 1%).

## Host specification

| Item | Value |
|---|---|
| OS | Windows 11 22H2 |
| Docker | Docker Desktop 29.9.2 (WSL2 backend) |
| CPU/RAM | single development laptop — shared with IDE, browser and Docker Desktop |
| Stack | nginx (TLS edge) → api → postgres:16-alpine + redis:7-alpine, single Compose network |
| Data | deterministic seed, demo tenant |

These numbers are from a development laptop, not a production server. Treat them as a lower
bound: any production host outperforms this environment.

## Scenario

`tools/k6/scan-match-load.js` — two concurrent scenarios:

- **scans**: constant VUs POSTing `/api/v1/trace/scans` with a scoped device API key +
  per-request idempotency keys; expected statuses 200/409/422.
- **match**: constant VUs GETting `/api/v1/procurement/vendor-invoices` (three-way-match list)
  with a bearer token.

Thresholds enforced by the script: `http_req_failed < 1%`, zero unexpected responses,
`p95 < 300 ms` per scenario.

Prerequisite: the demo admin must have TOTP enrolled — the user security gate
requires MFA for admin-role users before any API access. The script's `setup()`
handles the login-challenge flow with a real `MFA_CODE`.

## Results — 2026-12-25 (smoke)

Scenario: `SCAN_VUS=10 MATCH_VUS=10 DURATION=1m` via `grafana/k6:0.53.0` on the
Compose network (TLS edge), demo admin authenticated with a real TOTP code.

```text
running (1m02.2s), 20/20 VUs, 912 complete and 0 interrupted iterations

  checks.................: 100.00%  912/912   (threshold rate>0.99 ✓)
  http_req_failed........: 0.00%    0/917     (threshold rate<0.01 ✓)
  unexpected_responses...: 0                  (threshold count==0 ✓)
  http_req_duration......: avg=19.41ms  p(90)=24.04ms  p(95)=40.09ms  p(99)=227.04ms
    scenario:match.......: p(95)=14.08ms   (threshold p95<300 ✓)
    scenario:scans.......: p(95)=52.88ms   (threshold p95<300 ✓)
```

All four thresholds green at demo scale: match p95 14 ms, scan p95 53 ms, zero
unexpected responses, zero failed requests.

## Honest caveats

- k6 runs on the same host as the stack — contention from the generator itself is inherent.
- The scan scenario intentionally exercises the duplicate-scan 409 path and the idempotency
  path; both are expected business responses, not errors.
- No database tuning beyond the defaults; no connection-pool tuning; single instance.
- Production capacity proof (100 concurrent users, 10k txns/hr) is out of scope for v1.0 —
  recorded Partial in the coverage matrix (TECH-065…TECH-071).
