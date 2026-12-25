# Guide vs Implementation · Drift Reconciliation (v1.0.0)

Purpose: the project guide v3.0 (HICAP edition) is the source of truth for scope; this document
reconciles every place the shipped code deliberately or accidentally differs from the guide's
text. Rule: drift is either fixed, or recorded here with a reason — never silently ignored.

## Drift fixed in v1.0 (guide claims that are now true)

| # | Guide claim | State before | What changed |
|---|---|---|---|
| 1 | 361-row coverage matrix | 42 curated rows; validator only warned | `scripts/generate-coverage-matrix.mjs` now emits the full 361-row baseline + matrix; CI enforces `--min-rows=361` and re-runs the generator (asserts 146/88/127) |
| 2 | runbook with timed restore drill | missing | `docs/runbook.md` with 5 playbooks + drill log; drill executed against the live stack |
| 3 | ADR index (Appendix C, 8 records) | missing | `docs/adr/0001…0008-*.md`, each naming the code it forces |
| 4 | Threat model | missing | `docs/threat-model.md` (STRIDE + OWASP mapping, SEC-066 evidence) |
| 5 | OSS inventory | missing | `docs/oss-inventory.md` (TECH-057/SEC-069 evidence) |
| 6 | Load-test note | missing | `docs/load-test.md` with host spec, scenario, p95 and honest caveats |
| 7 | Demo script | missing | `docs/demo-script.md`, aligned to the §13 timeline |
| 8 | CHANGELOG / LICENSE | missing | `CHANGELOG.md`, MIT `LICENSE` |
| 9 | Security docs gated, MFA bypass notes stale | docs open; bypass codes in repo | bypass codes removed from code + docs; `/openapi` admin-gated |

## Drift recorded as accepted difference (guide text vs shipped reality)

| # | Guide text | Shipped reality | Why |
|---|---|---|---|
| 10 | "shadcn/ui" in frontend stack | Tailwind v4 + hand-rolled components | guide's component sketches are the design reference; no shadcn dependency — recorded, deliberate |
| 11 | "TanStack Query/Table" | TanStack Query only; grids are custom tables | Query is used as designed; Table omitted — dense grids use native tables |
| 12 | "Recharts" | hand-built SVG charts | Pareto/donut/funnel rendered without a chart lib |
| 13 | "Quartz.NET" in the stack list | Worker service with plain `PeriodicTimer` loops | no cron library needed at this scale; worker has outbox/PM/CBM loops |
| 14 | "FluentValidation" | boundary validation in services/records | no FluentValidation dependency; validation lives at module boundaries |
| 15 | "ETag / cache validators" on GETs | no ETag support | not implemented in v1.0 |
| 16 | "pgAudit covers database logging" (guide Q&A §13) | pgAudit not installed | SEC-075 recorded Out with rationale; app-level audit covers app events |
| 17 | "journal balance DB triggers" wording | balance enforced in `finance.assert_balanced()` before insert | same guarantee, application-enforced — guide Appendix B uses this name |
| 18 | "ten services" in compose | eleven services + named volumes | guide wording vs actual file; ADR 007 states the real count |
| 19 | Baseline spreadsheet (361 rows) in repo | regenerated CSVs in `docs/` | source sheet is external; the generator script is the reproducible source |
| 20 | "slo.yml" dev profile deliverable | not shipped | Phase 7 item (production observability) |
| 21 | "threat-model", "oss-inventory", "load-test", "ADRs" as Phase 6 outputs | now shipped (this commit) | closed |

## Honest status notes (same numbers, sharper words)

- Out-of-scope items carry written rationales in `docs/coverage-matrix.csv` `notes` — the
  matrix, not this file, is the source of record.
- The outbox dispatcher is a working scaffold: enqueue/retry are real, delivery is a no-op
  until a consumer is attached (ADR 004). Guide wording "outbox events on every transition" is
  true for enqueue; "delivered" is not claimed.
- The generator asserts the guide's published family totals (146/88/127). If reality ever
  diverges from those targets, the generator fails CI and this document is where the
  re-balancing decision gets recorded.
