# Phase 3 Evidence — Production, Costing & Maintenance

Date: 2026-12-23 · Branch: `feature/phase-2` (work uncommitted)

This file records what Phase 3 delivers, where it lives, and the verification evidence.

## 1. Deliverables by area

| Area | Delivered | Key files |
|---|---|---|
| Production — work centres & BOM/routing | `production.work_centres`, `boms`, `bom_lines`, `bom_operations`; work-centre labour/overhead rates; multi-level BOM editor API (components + routing operations + scrap allowance) | `src/Modules/Production/Entities/ProductionEntities.cs`, `Persistence/ProductionConfiguration.cs`, `Services/BomService.cs`, `Contracts/ProductionContracts.cs`, `ProductionModule.cs` |
| Production — standard cost roll-up | Recursive roll-up values sub-assembly BOMs from their own BOM standard and other components at item standard cost; applies scrap allowance; persists material/labour/overhead/total standard onto the BOM and returns the traced line breakdown (`FromSubAssembly` flag) | `Services/BomService.cs` (`RollUpAsync`) |
| Production — production orders | Order lifecycle `planned → released → in_progress → received → closed`; standards snapshot at creation; material issue FIFO to WIP; operation confirmation (actual minutes → labour + overhead absorption); output receipt with good/scrap quantities and batch; guards on duplicate issue/confirm and early receipt/close | `Services/ProductionOrderService.cs`, `Seeding/ProductionSeedContributor.cs` |
| Production — costing & variance | Order variance (standard − actual; positive favourable): material price + usage + yield decomposition, labour, overhead and rate variance, per-line material variance detail; standard-for-output vs actual totals | `Services/ProductionOrderService.cs` (`GetVarianceAsync`) |
| Production — MRP-lite & draft PR | Multi-level BOM explosion to leaf items, netted against unrestricted on-hand and open PO quantity expected within the horizon; estimated shortage cost; one-click draft purchase requisition via Procurement (`PR-*`, title `MRP draft — …`) | `Services/BomService.cs` (`GetMrpAsync`, `CreateMrpDraftPrAsync`) |
| Production — MES-lite & OEE | Device API endpoint with `X-Api-Key` scope `mes.postback` recording crew good/reject counts and downtime; OEE-lite per order/crew = quality% × availability% / 100 using planned minutes from the routing | `Services/ProductionOrderService.cs` (`RecordMesPostbackAsync`, `GetOeeAsync`), `ProductionModule.cs` |
| Maintenance — CMMS | `maintenance.assets` hierarchy (region → site → tower → shelter → equipment → component); work-order types preventive/corrective/breakdown/calibration; lifecycle `open → in_progress → completed → closed`; start sets asset `down`/`maintenance`, completion restores `operational`; breakdown closure requires failure code, cause code and RCA text | `src/Modules/Maintenance/Entities/MaintenanceEntities.cs`, `Persistence/MaintenanceConfiguration.cs`, `Services/MaintenanceService.cs`, `Contracts/MaintenanceContracts.cs`, `MaintenanceModule.cs` |
| Maintenance — spare parts | Work-order part issue (`maintenance.work_order_parts`) through Inventory FIFO issue (Dr 5100 Consumption / Cr 1300 Inventory), accumulating parts cost; labour cost at 45/hr and downtime minutes captured at completion | `Services/MaintenanceService.cs` (`IssuePartAsync`, `CompleteWorkOrderAsync`) |
| Maintenance — preventive schedules | Recurring schedules per asset; due schedules generate preventive work orders (`source = pm_schedule`) and advance `NextDueAt`; worker `pm-scheduler` runs hourly (initial 5-minute delay) and the API exposes manual `preventive/run` | `Services/MaintenanceService.cs` (`RunPreventiveAsync`), `src/Worker/ScheduledWorker.cs`, `Seeding/MaintenanceSeedContributor.cs` |
| Maintenance — reliability | Per-asset MTBF, MTTR, availability %, preventive compliance %, maintenance cost and open work orders; portfolio averages | `Services/MaintenanceService.cs` (`GetReliabilityAsync`) |
| Maintenance — CBM-lite sensors | Device endpoint with `X-Api-Key` scope `maintenance.sensor`; readings compared against the asset's monitored metric/threshold/direction; breach auto-raises a high-priority corrective work order (`failure_code = CBM`, `cause_code = THRESHOLD`, `source = sensor`) linked back on the reading | `Services/MaintenanceService.cs` (`RecordSensorReadingAsync`) |
| Shared platform — device API keys | `iam.api_keys` (SHA-256 `KeyHash`, scopes, revoked/expiry); `X-Api-Key` validation with `AUTH_API_KEY_INVALID` 401; admin endpoints `/api/v1/api-keys` guarded by `iam.apikey.manage`; seeded demo gateway key `serp-demo-device-key-2026` (scopes `mes.postback`, `maintenance.sensor`) | `src/Modules/Iam/Services/ApiKeyService.cs`, `Contracts/ApiKeyContracts.cs`, `IamModule.cs`, `Seeding/IamSeedContributor.cs`, `src/Shared/Errors/ErrorCodes.cs` |
| Shared platform — permissions, accounts & inventory | Permission keys 032–037 and Finance accounts `1310 Finished Goods`, `1410 Work in Process`, `2190 Labour & Overhead Applied`; `StockService.IssueToProductionAsync` (Dr 1410 / Cr 1300, source `production_issue`) alongside standard stock issue; Inventory read permissions extended for production/maintenance roles | `src/Modules/Iam/Seeding/IamSeedContributor.cs`, `src/Modules/Finance/Seeding/FinanceSeedContributor.cs`, `src/Modules/Inventory/Services/StockService.cs`, `InventoryModule.cs` |
| Migration | `20261222192945_Phase3ProductionCostingMaintenance` creates schemas/tables `production.*` (8 tables) and `maintenance.*` (5 tables) with indexes and FKs | `src/Shared/Migrations/*Phase3ProductionCostingMaintenance.cs` |
| Frontend | 7 new screens in two navigation groups: Production (Production Orders, BOM & Routing, MRP & Shortages, Costing & Variance); Maintenance (Maintenance Board, Asset Register, Machine Health) — BOM/routing detail & roll-up, order lifecycle actions + OEE-lite/MES panels, MRP explosion + draft PR, variance tiles & material detail, maintenance work-order board with parts/RCA modals + preventive schedules, hierarchical asset register with CBM thresholds, reliability metrics + sensor readings | `web/src/pages/{ProductionOrdersPage,ProductionBomsPage,ProductionMrpPage,ProductionCostingPage,MaintenanceBoardPage,MaintenanceAssetsPage,MachineHealthPage}.tsx`, `web/src/app/{router,AppShell}.tsx`, `web/src/lib/{api/client,ops}.ts` |

## 2. Seeded demo masters & devices

- Work centres: `WC-ASSY` Assembly Line (40/hr labour, 15/hr overhead), `WC-TEST` Integration & Test Bench (55, 20), `WC-SITE` Site Commissioning Crew (65, 25).
- Items: `ITM-7000` 5G Site Kit (finished, standard 988.5088), `ITM-8000` Mounting Bracket Kit (assembly, 83.44), `ITM-8001` Bracket Plate (45), `ITM-8002` Bolt Pack M12 (6), `ITM-8003` DC Power Cable Kit (12.5), `ITM-9000` Cooling Fan Spare (spares, 35).
- BOM-SUB (Mounting Bracket Kit BOM): `ITM-8001` × 1 + `ITM-8002` × 4, scrap 1%, operation "Cut & drill brackets" on `WC-ASSY` 15 min — standard material 69.69, labour 10.00, overhead 3.75, total 83.44.
- BOM-FG (5G Site Kit BOM): `ITM-8000` × 1 + `ITM-2000` × 1 + `ITM-3000` × 1 + `ITM-8003` × 2, scrap 2%, operations "Assemble site kit" (`WC-ASSY` 60 min) and "Integration & test" (`WC-TEST` 30 min) — standard material 896.0088, labour 67.50, overhead 25.00, total 988.5088.
- Production opening stock (`OPENING-P3-PROD`, Central Store / `BIN-A1`): `ITM-8001` 60 @ 45, `ITM-8002` 240 @ 6, `ITM-8000` 40 @ 88, `ITM-2000` 25 @ 468, `ITM-3000` 15 @ 325, `ITM-8003` 200 @ 12.5 (component costs above standard intentionally produce unfavourable price variance).
- Maintenance opening stock (`OPENING-P3-MAINT`): `ITM-9000` 10 @ 35.
- Asset hierarchy: `RG-NORTH` Northern Region → `SITE-42` Site 42 — Riyadh North → `TWR-42` Tower T-42 → `SHL-42` Shelter S-42 → `EQ-GNB-42` 5G gNodeB Radio Unit (2,160 h, monitored `temperature` > 75), `CMP-FAN-42` Cooling Fan Unit (monitored `fan_rpm` < 500), `EQ-GEN-42` Backup Power Generator (1,440 h, monitored `fuel_level` < 20).
- Preventive schedules: "Quarterly radio inspection" on `EQ-GNB-42` every 90 days (due today); "Monthly generator load test" on `EQ-GEN-42` every 30 days (due in 15 days).
- Device API key: `serp-demo-device-key-2026` — scopes `mes.postback`, `maintenance.sensor`.
- Temporary local MFA bypass: `000` (or `000000`) is accepted for MFA confirm/verify/step-up in this pre-deployment build; each use is written to audit as `mfa.dev_bypass_used`.

## 3. Posting rules & costing logic

| Business event | Debit | Credit |
|---|---|---|
| Production material issue (`production_issue`) | 1410 Work in Process (cost centre) | 1300 Inventory |
| Production output receipt (`production_output`) | 1310 Finished Goods | 1410 Work in Process + 2190 Labour & Overhead Applied |
| Maintenance spare part issue (`stock_issue`) | 5100 Consumption (cost centre) | 1300 Inventory |

Controls and formulas:

- Order standard snapshot: material = Σ (qty per unit × component cost; sub-assembly BOM standard where one exists, otherwise item standard) × (1 + scrap% / 100); labour/overhead = Σ operation standard minutes / 60 × work-centre rates; total = material + labour + overhead.
- Variance = standard − actual; positive is favourable. Price variance = (standard unit cost − actual unit cost) × actual quantity; usage variance = standard unit cost × (standard qty for output − actual qty); yield variance isolates scrap above the BOM allowance; rate variance = labour + overhead standard for output minus actual; total variance = material variance + rate variance.
- MRP: leaf requirements are exploded through sub-assemblies (scrap multipliers compound); on-hand = net unrestricted stock ledger quantity; open PO quantity = remaining quantity on non-draft/cancelled/closed POs expected within the horizon; shortage = max(0, required − on hand − open PO); draft PR lines are created for items with shortage > 0.
- OEE-lite: quality = good / (good + reject) × 100; availability = planned / (planned + downtime) × 100; OEE = quality × availability / 100, where planned minutes = Σ operation standard minutes × quantity planned, grouped per production order and crew.
- Reliability: MTBF = operating hours / breakdowns (or operating hours if none); MTTR = downtime hours / breakdowns; availability = MTBF / (MTBF + MTTR) × 100; PM compliance = on-time completed preventive work orders / preventive work orders; maintenance cost = parts cost + labour cost.
- CBM: a reading breaches when its metric equals the asset's monitored metric and the value crosses the alert threshold in the configured direction (`above` or `below`); each breach creates a corrective work order with priority `high`, failure code `CBM`, cause code `THRESHOLD` and source `sensor`.

## 4. API surface (all endpoints in OpenAPI, permission-protected unless noted device endpoint)

- **Production `/api/v1/production`**: work-centres GET/POST; boms GET/POST + `/{id}/roll-up` POST; mrp GET (`bomId`, `quantity`, `horizonDays`) + `mrp/draft-pr` POST; orders GET/POST + `/{id}` GET + `/{id}/release|issue-materials|receive|close` POST + `/{id}/operations/{operationId}/confirm` POST + `/{id}/variance` GET; mes-postbacks GET; oee GET.
- **MES device endpoint**: `POST /api/v1/mes/postback` — anonymous with `X-Api-Key` header (scope `mes.postback`), accepts order id or order number, crew, good/reject counts, downtime minutes.
- **Maintenance `/api/v1/maintenance`**: assets GET/POST + `/{id}` PATCH; work-orders GET/POST + `/{id}/start|parts|complete|close` POST; preventive-schedules GET/POST; `preventive/run` POST; reliability GET; sensor-readings GET.
- **CBM device endpoint**: `POST /api/v1/maintenance/sensor-readings` — anonymous with `X-Api-Key` header (scope `maintenance.sensor`), accepts asset id or asset code, metric, value, unit, recordedAt.
- **IAM `/api/v1/api-keys`**: GET/POST + `/{id}/revoke` POST (`iam.apikey.manage`).
- New permissions: `production.bom.manage`, `production.order.read`, `production.order.manage`, `maintenance.asset.manage`, `maintenance.workorder.read`, `maintenance.workorder.manage` (IDs 032–037).
- New document number prefixes: `PRO` (production orders), `MWO` (maintenance work orders).

## 5. Automated tests and verification

Commands run locally on 2026-12-23:

```text
tests/Unit (Debug)                                               -> 33 passed, 0 failed
tests/Integration (Debug, Testcontainers PG16 + Redis 7)         -> 36 passed, 0 failed
web: pnpm typecheck && pnpm build                                -> exit 0
OpenAPI export + openapi-typescript schema regeneration          -> exit 0
Fresh stack (down -v → up -d --no-build → seed --profile demo)   -> healthy, /health/ready 200
web: Playwright chromium (fresh stack, 8 tests)                  -> 8 passed, 0 failed
```

Phase 3 integration coverage (`tests/Integration/Phase3ProductionMaintenanceTests.cs`):

- Work centres, BOM list and exact cost roll-up (material 896.0088, labour 67.50, overhead 25.00, total 988.5088; `ITM-8000` sub-assembly line at 83.44); BOM editor create recomputes standard 103.75.
- MRP-lite explodes through `BOM-SUB` to leaf items (no `ITM-8000` line), nets on-hand/open POs, computes positive shortage cost, and `mrp/draft-pr` creates a draft `PR-*` with one line per short item.
- Production order lifecycle: `PRO-*` created `planned` with 2 operations and 4 material lines (`ITM-8000` qty per unit 1.02); early receipt and receipt before material issue rejected; release; issue materials posts `production_issue` journal with Dr 1410 WIP; duplicate issue rejected; operation confirmations capture actual minutes (66 + 30 min → labour 71.50, overhead 26.50, rate variance 87.00); duplicate confirm rejected; receive 2 good + 0.06 scrap `LOT-P3-01` posts finished goods stock and `production_output`; variance lines/counts and price/yield negative, total = material + rate; close and duplicate close rejected.
- MES postback without key 401; with demo device key records crew counts; OEE row quality 90.9%, planned minutes 180, availability below 100%, OEE > 0.
- Asset register hierarchy (`EQ-GNB-42` parent `SHL-42`), asset create + PATCH (operating hours/criticality); breakdown work order create → start (asset `down`) → spare part issue `ITM-9000` (parts cost 35) → completion blocked without full RCA → completion with failure/cause/RCA (labour 90, total 125, downtime 150 min, asset restored `operational`) → close.
- Reliability metrics (breakdowns ≥ 1, downtime ≥ 2.5 h, MTBF/MTTR/availability in range, maintenance cost ≥ 125); preventive run generates due PM work order and advances `NextDueAt`; CBM reading without key 401, safe reading 62 °C not breached, 82 °C breached against threshold 75 and auto-creates a sensor corrective work order.
- RBAC: outsider cannot create production orders; read-only viewer can GET orders/work orders but cannot POST orders or assets.

Test-suite adjustments: `Phase2ProcureToPayTests` trial-balance assertions for accounts 1300/5100 are now delta-based against a pre-issue baseline (Phase 3 legitimately posts WIP/finished goods/consumption journals on the shared integration database); `IamMfaTests` uses `111111` as its invalid-code sample because `000`/`000000` is the intentional pre-deployment MFA bypass.

### Playwright browser E2E (`web/e2e`)

On a freshly seeded stack, `cd web && pnpm e2e` runs 8 tests across `auth`, `approvals`, `audit`, `phase2` and `phase3` projects. `web/e2e/global-setup.ts` sends a warm-up probe before the run so the first browser login on a cold API container is not penalized while EF Core builds its model and Argon2 JIT warms up:

- `phase3.spec.ts` (production) — creates a production order for `BOM-FG` × 2 from `ST-CENTRAL`/`BIN-A1`, releases it, issues materials, confirms both operations, receives 2 good + 0.06 scrap as `LOT-P3-01` and closes it; posts an MES postback with the demo device key; rolls up `BOM-FG` (material 896.01, labour 67.50, overhead 25.00, total 988.51; sub-assembly source badge); runs MRP for 60 kits (`ITM-2000` short, `ITM-8003` covered) and creates a draft PR; opens Costing & Variance for the order (rate/yield variance tiles, `ITM-2000` standard 450.00 vs actual 468.00, unfavourable badges); verifies the OEE-lite row for Crew A and the `Good 10` postback on Production Orders.
- `phase3.spec.ts` (maintenance) — creates a breakdown work order on `EQ-GNB-42`, starts it, issues spare `ITM-9000` (parts cost 35.00), completes with `FAN_FAIL`/`BEARING_WEAR` + RCA (2 h, 150 min → labour 90.00) and closes it; runs due PM; creates a new schedule "Generator oil and coolant check" on `EQ-GEN-42` and runs due PM (generated 1); verifies the asset hierarchy and CBM thresholds on Asset Register, creates `EQ-ANT-01` under `SHL-42` (temperature > 70) and patches it to `maintenance`; posts safe (62 C) and breached (82 C) sensor readings with the device key (401 without key), then verifies Machine Health shows 99.9% availability, 125.00 maintenance cost, the breached reading linked to the auto-created work order (`CBM alert: 5G gNodeB Radio Unit temperature 82C`, source Sensor).

Screenshots written by the specs: `docs/screenshots/{dashboard,login-mfa,approvals-inbox,audit-verified,phase2-requisitions,phase2-purchase-orders,phase2-three-way-match,phase2-stock-onhand,phase2-finance-overview,phase3-boms,phase3-mrp,phase3-costing,phase3-production-orders,phase3-maintenance-board,phase3-assets,phase3-machine-health}.png`.
