# Santechture ERP · Demo Script (3 minutes, 7 screens)

Target: the timeline from guide §13 — a three-minute live demo across seven screens, run from a
cold start with seeded data, no terminal opened during the demo itself.

## Before the demo (the night before)

- Cold start proven: fresh clone → `scripts/up.sh` → deterministic seed → login verified.
- Seed reset: PR-0412, the sample invoice, KIT-0441 and PL-007 all match this script; no
  leftover rehearsal state (`scripts/reset.sh && scripts/seed.sh`).
- scan-sim terminal pre-positioned with one batch command and one duplicate payload in history.
- Demo credentials and the TOTP secret on a second screen — never in slide text.
- Evidence tabs open: CI run, coverage matrix, `AuditChainTamperTests` output, k6 summary,
  restore drill log.

## The 60-second pitch (spoken, numbers card in hand)

"361 requirements analysed, 146 built, 88 partial, 127 out of scope with a written reason each.
12 modules in one modular monolith, one command to run, 52 integration tests, a live HTTPS URL,
p95 under 300 ms — and a coverage matrix that keeps every claim honest."

## The three-minute demo

| Time | Screen | Do this | Say this |
|---|---|---|---|
| 0:00–0:20 | 01 · Login + MFA | Enter a wrong password once to show the generic error, then sign in as the warehouse-manager account with a TOTP code. | "JWT RS256 in a 15-minute access token, rotating refresh cookie, and TOTP for privileged roles. One generic error for bad credentials — no user enumeration." |
| 0:20–0:45 | 02 · Executive Dashboard | Read the KPI tiles left to right, then click the trace-exceptions tile to drill into the operational list behind it. | "An executive gets five questions answered on one screen — and every number is a link to the records behind it, not a decorative chart." |
| 0:45–1:20 | 04 → 03 → 05 · Requisition → Approvals → PO | Open requisition PR-0412 (12 VSAT terminal kits), point at the budget meter, approve it from My Approvals, show the approval timeline, then open the PO it generated. | "Approval routing is one workflow engine shared by every document type — the same engine routes PRs, payment proposals and QC overrides. Every step is an audit event." |
| 1:20–1:50 | 06 GRN → 07 Match | Receive against the PO with a QC-hold toggle on one line; open the invoice that is 4% over the PO price; show the hold banner, then release it with a written variance reason. | "No payment without three-way match. A variance beyond tolerance parks the invoice in a hold and forces a human to record why it is acceptable." |
| 1:50–2:25 | 20 Tower → 21 Explorer | Let scan-sim post a batch of kitting scans; watch the live feed and stage funnel move. Open the hierarchy tree for KIT-0441, then scan KIT-0441 again — show the duplicate toast and the 409 in the network tab. | "A duplicate scan is rejected by a unique index, not a warning toast. One recursive query walks the tree from supplier carton CT-22-014 down to site asset AS-007." |
| 2:25–2:45 | 25 · Audit Explorer | Click "Verify chain" and show the green result; show the tamper test that flips one character and makes the verifier fail at that exact event. | "Audit events are append-only and hash-chained. A test proves the verifier catches a single-byte edit — tamper-evident, not a promise." |
| 2:45–3:00 | 27 · Health + CI | Show `/health/ready`, the green GitHub Actions run, and open `docs/coverage-matrix.csv`. | "One command to run it, plus tests, coverage, Trivy, ZAP baseline, gitleaks and k6 on every push — and a 361-row matrix that keeps me honest." |

## The close

End with the coverage sentence and stop:

"I analysed 361 requirements, built 146, and I can show you the evidence for each one — and the
reason for each one I did not."

## Rehearsal checklist

- 60-second pitch run twice on a stopwatch — must not exceed 70 seconds.
- Demo video recording downloaded locally and opened once to confirm it plays offline.
- Hostile questions: re-read Q1–Q18 in the guide; pick the two you fear most, rehearse twice.
- Numbers card ready: 361 · 146 · 88 · 127 · 40% · 12 modules · 27 screens · 8 phases ·
  live HTTPS URL · p95 < 300 ms · ≥70% coverage.
