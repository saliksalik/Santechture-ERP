# Phase 4 Evidence — Track & Trace + Quality

Date: 2026-12-23 · Branch: `feature/Phase-4` (work uncommitted)

This file records what Phase 4 delivers, where it lives, and the verification evidence.

## 1. Deliverables by area

| Area | Delivered | Key files |
|---|---|---|
| Trace — masters | `trace.routes`, `trace.route_stages`, `trace.product_routes`, `trace.serial_patterns`; route surface API with ordered stages and `RequiresInspection` gate flag; product→route mapping; serial pattern registry with next sequence | `src/Modules/Trace/Entities/TraceEntities.cs`, `Persistence/TraceConfiguration.cs`, `Contracts/TraceContracts.cs`, `Services/TraceService.cs`, `TraceModule.cs` |
| Trace — serial identity & QR labels | Deterministic serial format `PREFIX-YYYY-NNNNNN` and payload `T1\|type\|year\|seq\|check` (check char = weighted char sum mod 36 over `T1\|type\|year\|seq`); device/kit/carton/crate/pallet/asset patterns; label print increments count and records `trace.label.print` audit; reprints require a reason | `Services/TraceSerial.cs`, `Services/TraceService.cs` (`PrintLabelsAsync`) |
| Trace — supplier receipts | Receive a supplier carton (`CTN-*`) with counted device children (`DV-*`), parent links, `in` scan events and reconciliation counters; declared vs counted mismatch raises an open `quantity_mismatch` exception | `Services/TraceService.cs` (`ReceiveSupplierCartonAsync`) |
| Trace — scan engine | `in/out/consume/pack/unpack/qc/decommission`; dual auth (device `X-Api-Key` scope `trace.scan.write` or JWT permission); mandatory `Idempotency-Key`; guards: unknown unit `422 TRACE_UNKNOWN_UNIT`, invalid stage `422 TRACE_INVALID_STAGE`, out-of-sequence `422 TRACE_OUT_OF_SEQUENCE`, closed/consumed units `422 TRACE_UNIT_CLOSED`/`TRACE_UNIT_CONSUMED`, active hold `422 HOLD_ACTIVE`, QC gate `422 QC_GATE_BLOCKED`, duplicate scan `409 TRACE_DUPLICATE_SCAN` with `originalEventId`/`originalOccurredAt` extensions plus an open `duplicate_scan` exception; pack consumes children (partial unique index `uq_unit_consumed_once`), unpack releases them; moving a unit cascades its consumed children; entering ACCEPTANCE derives an asset tag (`AST-*`) and extends a `trace.serial_ranges` range; batch endpoint up to 500 items with per-item results | `Services/TraceScanService.cs`, `Persistence/TraceConfiguration.cs` |
| Trace — holds, exceptions, overrides | Unit- or stage-level holds (`installation`/`documentation`/`quality`) with release reason; exceptions never silently dropped and are resolved with notes; overrides require `trace.override.request` + TOTP step-up (`X-MFA-Token`) + reason + another active user as second approver; outcome `override` (advances bypassing gate/hold) or `rescan` (unit already past stage) recorded on `trace.overrides` + scan event | `Services/TraceScanService.cs` (`CreateHoldAsync`, `ReleaseHoldAsync`, `RequestOverrideAsync`, `ResolveExceptionAsync`) |
| Trace — decommission | `POST /trace/decommission-records` requires a recorded QC disposition, witness name, another active approver, reason and disposition (`scrap`/`refurbish`/`return`/`disposal`); moves the unit and its consumed children to `DECOMMISSION` as `decommissioned`; `trace.decommission_records` register | `Services/TraceScanService.cs` (`DecommissionAsync`) |
| Trace — control tower & reconciliation | `trace.stage_reconciliation` counters maintained on every stage transition (including cascades) so `variance = in − out − live WIP = 0`; stage funnel (in/out/WIP/gated/holds), reconciliation rows, KPIs (total/WIP units, open exceptions, active holds, scans today, duplicate rejections today), live scan feed | `Services/TraceAnalyticsService.cs`, `Services/TraceScanService.cs` (`RecordStageTransitionAsync`) |
| Quality — masters | `quality.defect_codes` (severity minor/major/critical), `quality.sampling_plans` (lot range, sample size, accept/reject) with lot-size lookup, `quality.inspection_templates` + checklist items | `src/Modules/Quality/Entities/QualityEntities.cs`, `Persistence/QualityConfiguration.cs`, `Contracts/QualityContracts.cs`, `Services/QualityService.cs`, `QualityModule.cs` |
| Quality — inspections & dispositions | `quality.inspections` + `quality.inspection_results` (`QCI-*`), pass/fail/na per checkpoint; dispositions `accept`/`rework`/`block`/`reject` (second disposition rejected); `block`/`reject` auto-raises an NCM (`NCM-*`) linked back to the inspection; `accept` after stage entry clears the trace QC gate | `Services/QualityService.cs` (`CreateInspectionAsync`, `RecordDispositionAsync`, `HasAcceptedInspectionAsync`, `HasQcConfirmationAsync`) |
| Quality — NCM / CAPA | `quality.ncms` (`NCM-*`) with inspection/serial/stage/defect links; `quality.capa_actions` (`CAPA-*`) corrective/preventive with owner/due date; closing requires evidence file name or closure notes; closing the last CAPA closes the NCM (adding a CAPA reopens it) | `Services/QualityService.cs` (`ListNcmsAsync`, `CreateNcmAsync`, `AddCapaAsync`, `CloseCapaAsync`) |
| Quality — analytics | Defect Pareto (counts, share, cumulative %, unclassified bucket) over NCMs; analytics summary (inspections, pass rate, open NCMs, CAPA closure rate), Pareto and 14-day trend of inspections/failed/NCMs | `Services/QualityService.cs` (`GetParetoAsync`, `GetAnalyticsAsync`) |
| IAM & errors | Permission keys 038–050 (`trace.*` 038–046, `quality.*` 047–050); demo device key `serp-demo-device-key-2026` scopes updated to include `trace.scan.write` (idempotent scope upgrade for existing keys); new error codes `TRACE_DUPLICATE_SCAN`, `TRACE_UNKNOWN_UNIT`, `TRACE_INVALID_STAGE`, `TRACE_OUT_OF_SEQUENCE`, `TRACE_UNIT_CLOSED`, `TRACE_UNIT_CONSUMED`, `HOLD_ACTIVE`, `QC_GATE_BLOCKED`, `QC_CONFIRMATION_REQUIRED` | `src/Modules/Iam/Seeding/IamSeedContributor.cs`, `src/Shared/Errors/ErrorCodes.cs` |
| Migration | `20261223131432_Phase4TraceQuality` creates schema `trace` (12 tables) and `quality` (8 tables), indexes, FKs and the partial unique consume index | `src/Shared/Migrations/*Phase4TraceQuality.cs` |
| Device simulator | `tools/scan-sim/main.py` stdlib-only simulator posting scans with `X-Api-Key` + `Idempotency-Key`; supports `--serials/--stage/--scan-type/--child-serials/--count/--interval/--inject-duplicate/--inject-out-of-sequence`, idles when no serials; container `CMD python main.py`; compose environment `TRACE_API_URL`/`SCAN_SIM_API_KEY` | `tools/scan-sim/main.py`, `tools/scan-sim/Dockerfile`, `deploy/docker-compose.yml` |
| Frontend | 8 screens in two navigation groups — Track & Trace (Trace Control Tower, Trace Explorer, Scan Console, Serials & Packing, Decommission Register) and Quality (Inspections, NCM / CAPA, Quality Analytics): live fan-out/reconciliation/KPIs/feed, holds & exceptions with resolve/release modals, genealogy + event trail + asset serial range, scan console with problem details and MFA step-up override, receipt creation + unit provisioning + QR label printing (`qrcode.react`), governed decommission, template-driven inspections + dispositions, NCM/CAPA lifecycle, Pareto/trend/sampling lookup | `web/src/pages/{TraceControlTowerPage,TraceExplorerPage,TraceScanConsolePage,TracePackingPage,TraceDecommissionPage,QualityInspectionsPage,QualityNcmPage,QualityAnalyticsPage}.tsx`, `web/src/app/{router,AppShell}.tsx`, `web/src/lib/{api/client,ops}.ts` |

## 2. Seeded demo masters & devices

- Route `equipment-integration` (Equipment integration route) with 8 stages: `RECEIVING` 1, `KITTING` 2, `DISPATCH` 3, `INSTALL` 4, `TESTING` 5 (**requires inspection**), `ACCEPTANCE` 6, `HANDOVER` 7, `DECOMMISSION` 8.
- Serial patterns: `device → DV/D`, `carton → CTN/C`, `kit → KIT/K`, `crate → CRT/R`, `pallet_out → PLT/P`, `pallet_in → PLI/I`, `asset → AST/A`; next sequences advanced when the seeded receipt is created.
- Product routes: `ITM-2000` (5G Antenna Unit), `ITM-3000` (Network Switch 24-port), `ITM-7000` (5G Site Kit) → `equipment-integration`.
- Seeded supplier receipt: carton `CTN-{year}-000001` (`packed`, declared 2 / counted 2) at `RECEIVING` with children `DV-{year}-000001` and `DV-{year}-000002` (status `active`, parent = carton), `in` scan events (`seed:{id}:in`) and `RECEIVING` reconciliation `inCount = 3`.
- Quality defect codes: `DEF-SOLDER` Cold Solder Joint (process/major), `DEF-SCRATCH` Enclosure Scratch (cosmetic/minor), `DEF-FW` Firmware Mismatch (design/critical), `DEF-CONN` Loose Connector (installation/major).
- Sampling plans: `SP-A` 1–50 → sample 5 / accept 0 / reject 1; `SP-B` 51–200 → sample 20 / accept 1 / reject 2; `SP-C` 201–1000 → sample 50 / accept 2 / reject 3.
- Inspection templates: `TPL-TEST` (stage `TESTING`: Visual inspection, Power-on self-test, RF / VSWR check, Firmware version verified) and `TPL-ACCEPT` (stage `ACCEPTANCE`: Serial label verified, Documentation pack complete, Asset tag applied).
- Device API key `serp-demo-device-key-2026` — scopes `mes.postback`, `maintenance.sensor`, `trace.scan.write`.

## 3. Rules & formulas

| Business rule | Behaviour |
|---|---|
| Serial & payload | `PREFIX-YYYY-NNNNNN`; payload `T1\|type\|year\|seq\|check` where `check = alphabet[Σ(char × (index+1)) mod 36]` over `T1\|type\|year\|seq` (`alphabet = 0-9A-Z`). Type codes: D device, K kit, C carton, R crate, I pallet_in, P pallet_out, A asset. |
| Scan transitions | `out` at the unit's current stage leaves it after hold + QC gate checks and advances to the next stage (final/HANDOVER→DECOMMISSION requires the decommission flow). `in` at the current stage is an arrival acknowledgement; `in` at the next stage advances after the same leave checks. Events record the scan stage and qty. |
| Duplicate guard | Reusing an `Idempotency-Key` or repeating a same unit/stage/scan-type movement returns `409 TRACE_DUPLICATE_SCAN` with `originalEventId`, `originalOccurredAt`, `originalStatus`, `unitSerial`, `stageCode`, `scanType`, `deviceId`, `exceptionNo` and writes an open `duplicate_scan` exception. A child unit can be consumed only once (partial unique index). |
| QC gate | Leaving a stage with `RequiresInspection` requires an accepted inspection (`disposition = accept`) for that serial and stage whose `inspectedAt >= stageEnteredAt`; otherwise `422 QC_GATE_BLOCKED` with an open exception. |
| Holds | Active hold matching `(unitSerial, stage)` or stage-wide blocks leaving/packing/consuming/decommission via `422 HOLD_ACTIVE`; QC scans are allowed; release records actor, time and reason. |
| Overrides | `POST /trace/overrides` requires `trace.override.request` + fresh `X-MFA-Token` step-up, reason and a different active user as second approver. If the unit is still at the stage, `out` advances bypassing gate/hold (`override` event); if it already moved, a `rescan` event is recorded without state change. |
| Asset derivation | Entering `ACCEPTANCE`, devices/kits without an asset tag receive the next `AST-YYYY-NNNNNN` serial and extend the contiguous `trace.serial_ranges` range for that prefix/year/product. |
| Decommission | Requires a recorded QC disposition (`QC_CONFIRMATION_REQUIRED` otherwise), witness, different active approver, reason and disposition; unit plus consumed children move to `DECOMMISSION` as `decommissioned`; later scans return `422 TRACE_UNIT_CLOSED`. |
| Reconciliation | Every stage transition (including cascaded consumed children) increments `out` on the from-stage and `in` on the to-stage; live WIP counts all units at the stage, so `variance = in − out − wip` stays 0; KPIs count units, active/packed WIP, open exceptions, active holds, scans since 00:00 UTC and today's duplicate_scan exceptions. |
| Quality analytics | Pass rate = accepted dispositions / all inspections × 100; CAPA closure rate = closed CAPAs / all CAPAs × 100; Pareto groups NCMs by defect code (missing code → `UNCLASSIFIED`) with rounded share/cumulative %; trend covers the last 14 UTC days of inspections, failed dispositions (`block`/`reject`) and NCMs raised. |

## 4. API surface

- **Trace `/api/v1/trace`** (JWT + permission unless noted): `routes` GET/POST (`trace.master.manage`), `product-routes` GET/POST (`trace.master.manage`), `serial-patterns` GET, `units` GET/POST (`trace.unit.read` / `trace.master.manage` or `trace.receipt.post`), `units/{serial}?year=` GET, `receipts` POST (`trace.receipt.post`), `labels` POST (`trace.label.print`), `holds` GET/POST (`trace.hold.release` or `trace.master.manage`), `holds/{id}/release` POST (`trace.hold.release`), `exceptions` GET, `exceptions/{id}/resolve` POST (`trace.master.manage` or `trace.override.request`), `overrides` POST (`trace.override.request` + step-up), `control-tower` GET and `reconciliation` GET (`trace.tower.read`), `decommission-records` GET/POST (`trace.decommission.approve`).
- **Scan device endpoints**: `POST /api/v1/trace/scans` and `POST /api/v1/trace/scans/batch` — anonymous with `X-Api-Key` (scope `trace.scan.write`) or JWT with `trace.scan.write`; `Idempotency-Key` header required for single scans (header or per-item key for batch).
- **Quality `/api/v1/quality`**: `defect-codes` GET/POST, `sampling-plans` GET/POST, `sampling-plans/sample-size?lotSize=` GET, `templates` GET/POST, `inspections` GET/POST, `inspections/{id}/disposition` POST (`quality.inspection.record` for writes), `ncm` GET/POST, `ncm/{id}/capa` POST, `capa/{id}/close` POST (`quality.ncm.manage`), `pareto` GET, `analytics` GET.
- New permissions 038–050: `trace.master.manage`, `trace.receipt.post`, `trace.label.print`, `trace.unit.read`, `trace.tower.read`, `trace.scan.write`, `trace.override.request`, `trace.hold.release`, `trace.decommission.approve`, `quality.master.manage`, `quality.inspection.record`, `quality.ncm.manage`, `quality.analytics.read`.
- New document number prefixes: `TEX` (trace exceptions), `QCI` (inspections), `NCM` (non-conformances), `CAPA` (CAPA actions).

## 5. Automated tests and verification

Commands run locally on 2026-12-23:

```text
tests/Unit (Release)                                             -> 33 passed, 0 failed
tests/Integration (Release, Testcontainers PG16 + Redis 7)       -> 37 passed, 0 failed
web: pnpm typecheck && pnpm build                                -> exit 0
OpenAPI export + openapi-typescript schema regeneration          -> exit 0
Docker images rebuilt (api, worker, nginx, scan-sim)             -> exit 0
Fresh stack (down -v → up -d --no-build → seed --profile demo)   -> healthy, all 13 seed contributors incl. Quality/Trace
web: Playwright chromium (fresh stack, 9 tests across 6 projects)-> 9 passed, 0 failed
scan-sim smoke (container on compose network)                    -> out-of-sequence 422 (expected), out@RECEIVING 200, duplicate 409 TRACE_DUPLICATE_SCAN originalEventId (expected), exit 0
```

Phase 4 integration coverage (`tests/Integration/Phase4TraceQualityTests.cs`):

- Seeded quality/trace masters: defect codes, 3 sampling plans, sample-size lookup for lot 120 → `SP-B` sample 20, `TPL-TEST` 4 checkpoints, 8-stage route with `TESTING` gate, 3 product routes, 7 serial patterns.
- Receipt with declared 3 / counted 2 → `CTN-*` carton payload `T1|C|…`, two `DV-*` children with payload `T1|D|…`, open `quantity_mismatch` exception resolved; label print (count 1), reprint rejected without reason, reprint with reason (count 2, reprint flag) and `trace.label.print` audit.
- Scan auth & guards: 401 without credentials, 403 JWT without permission, 401 wrong-scope device key, 422 unknown unit / invalid stage / out-of-sequence, duplicate `out` 409 with `originalEventId`/`originalOccurredAt`/`unitSerial`/`stageCode`/`deviceId`/`exceptionNo`, idempotency-key reuse 409, hold blocks with `HOLD_ACTIVE` and `holdId` until released.
- QC gate: moving to `TESTING` then `out` returns `QC_GATE_BLOCKED`; recording a checklist inspection still blocked until disposition `accept` (second disposition rejected); `out` then derives an `AST-*` asset tag and an asset serial range visible on the unit detail with ancestor carton genealogy.
- Failed inspection (`fail` checkpoint, `DEF-FW`) with disposition `block` auto-creates `NCM-*`; CAPA added (`CAPA-*`), closing requires evidence/notes (empty rejected), closing the last CAPA closes the NCM; Pareto contains `DEF-FW` ending at 100% cumulative; analytics reports totals, pass rate, CAPA closure and 14-day trend.
- Overrides: operator 403; admin without `X-MFA-Token` 403 `AUTH_MFA_REQUIRED` (`stepUpRequired`); self-approval 400; valid override produces `override` event, moves unit to `ACCEPTANCE`, derives asset tag and records reason/approver/override id; repeating returns `rescan`; scan stage checks stay intact.
- Packing & genealogy: kit `KIT-*` created via provisioning; second receipt children packed into kit (parent consumed, 2 consume events, kit `packed`); duplicate consume via second kit returns 409 (`scanType = consume`); moving kit to `KITTING` cascades children (affected 3); unpack releases children (active, no parent); JWT operator consume + duplicate direct consume 409.
- Batch scans: one valid `out` and one unknown serial → total 2, succeeded 1, failed 1 with `TRACE_UNKNOWN_UNIT`.
- Decommission: missing QC disposition 422 `QC_CONFIRMATION_REQUIRED`; operator 403; admin records `DECOMMISSION`/`scrap` with approver; unit becomes `decommissioned` at `DECOMMISSION`, listed in the register, further scans 422 `TRACE_UNIT_CLOSED`.
- Control tower & reconciliation after the full flow: 8 stages, every reconciliation row `variance = 0`, duplicate rejections ≥ 2, open exceptions > 0, live feed populated; quality defect code creation and RBAC checks (viewer can read units but not tower/labels; outsider denied quality/trace reads).

### Playwright browser E2E (`web/e2e`)

On a freshly seeded stack, `cd web && pnpm e2e` runs 9 tests across `auth`, `approvals`, `audit`, `phase2`, `phase3` and `phase4` projects. `phase4.spec.ts` covers the full exit demo through the UI:

- Trace Control Tower baseline (Balanced reconciliation, QC gate badge); Serials & Packing receipt declared 3 / counted 2 (discrepancy exception badge, carton + 2 device serials) and QR label print (SVG + `T1|D|…` payload).
- Scan Console advances both devices RECEIVING → KITTING → DISPATCH → INSTALL; device2 `out` at TESTING shows HTTP 422 `QC_GATE_BLOCKED`; Inspections records `TPL-TEST` checklists for both devices and records `Accept` dispositions; back on Scan Console device1 clears the gate and shows its derived `AST-*` asset tag, then device2 is overridden via MFA step-up with the second approver (authenticator dialog, `override` recorded).
- Duplicate scan injection with the demo device key returns `409 TRACE_DUPLICATE_SCAN` with `originalEventId` and `exceptionNo`; Trace Explorer finds device1, shows ancestry (carton), derived asset serial range and event trail.
- NCM / CAPA: creates an NCM with `DEF-FW`, adds a corrective CAPA, closes it with evidence and confirms the NCM closes; Quality Analytics shows the `DEF-FW` Pareto row and sampling lookup for lot 120 (sample 20, accept 1, reject 2); Decommission Register retires device2 as `scrap` at `DECOMMISSION`; final Control Tower refresh stays Balanced with duplicate rejections > 0 and the duplicate exception listed.

Screenshots written by the specs: `docs/screenshots/{dashboard,login-mfa,approvals-inbox,audit-verified,phase2-requisitions,phase2-purchase-orders,phase2-three-way-match,phase2-stock-onhand,phase2-finance-overview,phase3-boms,phase3-mrp,phase3-costing,phase3-production-orders,phase3-maintenance-board,phase3-assets,phase3-machine-health,phase4-control-tower,phase4-packing,phase4-inspections,phase4-scan-console,phase4-explorer,phase4-ncm-capa,phase4-quality-analytics,phase4-decommission,phase4-control-tower-final}.png`.

## 6. Notes

- The QC gate compares `inspectedAt` against the unit's `stageEnteredAt`, so an inspection must be recorded after the unit enters the gated stage (realistic station flow; the E2E spec follows it).
- Packing consumes child serials; the partial unique index `uq_unit_consumed_once` prevents a unit from being consumed twice (even after unpack), so unpack releases children for further movement but they must not be re-packed.
- Scan-console selects carry explicit `aria-label`s (`Scan type`, `Stage`) for stable accessible names.
- No git commit or push was performed; all Phase 4 changes are uncommitted on `feature/Phase-4`.
