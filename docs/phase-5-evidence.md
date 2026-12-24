# Phase 5 Evidence — Order-to-Cash, Fixed Assets & Reporting

Date: 2026-12-24 · Branch: `feature/Phase-4` (work uncommitted)

This file records what Phase 5 delivers, where it lives, and the verification evidence.

## 1. Deliverables by area

| Area | Delivered | Key files |
|---|---|---|
| Sales — customers & pricing | Customer master (`CUST-*`) with credit limit and payment terms (`0` = advance customer), customer exposure view (open orders + outstanding invoices vs credit limit) and account statement (invoices + receipts); customer-specific price lists with validity windows and upsert by `(customer, item, validFrom)` | `src/Modules/Sales/Entities/SalesEntities.cs`, `Persistence/SalesConfiguration.cs`, `Contracts/SalesContracts.cs`, `Services/SalesService.cs`, `SalesModule.cs` |
| Sales — quotations & orders | Draft quotations (`QTN-*`) with explicit or price-list resolved unit price; conversion to sales order (`SO-*`) with credit control — advance customers require `advanceReceived ≥ subtotal` (`Advance payment required`), credit customers hold when `exposure + subtotal > creditLimit` (`Credit limit exceeded`); finance credit release (`sales.credit.release`) confirms the order, records release actor/time/notes and clears the hold; orders move `confirmed → partially_fulfilled / fulfilled → invoiced` | `Services/SalesService.cs` (`ConvertQuotationAsync`, `ReleaseCreditAsync`, `GetCustomerExposureAsync`) |
| Sales — fulfilment & billing | Delivery notes (`DN-*`) dispatch remaining order quantities via Inventory FIFO/FEFO stock issue (`IssueForDispatchAsync`, journal Dr 5100 COGS / Cr 1300 inventory, source `sales_dispatch`), capturing carrier, tracking and picked batch numbers; sales invoices (`SINV-*`) from an uninvoiced delivery with VAT % and WHT % defaulted from active Finance tax rules (`VAT15` 15%, `WHT1` 1%), per-line tax/WHT, `total = subtotal + VAT − WHT`, due date = invoice date + customer terms; journal Dr 1200 AR / Dr 1450 WHT receivable / Cr 4100 revenue / Cr 2200 sales tax payable; duplicate invoice on the same delivery rejected | `Services/SalesFulfilmentService.cs`, `src/Modules/Inventory/Services/StockService.cs` (`IssueForDispatchAsync`) |
| Sales — collections, AR & complaints | Customer receipts (`RCPT-*`) with automatic oldest-first allocation or validated manual allocations; invoice status `open`/`partial`/`paid`; unallocated remainder held as customer advance (Cr 2300); journal Dr 1000 cash / Cr 1200 AR allocated / Cr 2300 advances; AR ageing buckets 0–30 / 31–60 / 61–90 / 90+ by invoice age from invoice date; customer statement; complaint log (`CMP-*`) linked to customer, optional order/invoice and batch number, severity low/medium/high, closed with resolution notes | `Services/SalesReceiptsService.cs` (`CreateReceiptAsync`, `GetArAgeingAsync`, `GetCustomerStatementAsync`, `CreateComplaintAsync`, `ResolveComplaintAsync`) |
| Fixed assets lite | Asset register (`FA-*`) with cost, useful life, salvage, accumulated depreciation, NBV, custodian/location and QR tag payload `FA\|{assetNo}\|{yyyyMMdd}\|{cost:0.00}`; capitalisation from PO/GRN references; custody reassignment; monthly straight-line depreciation run (idempotent per asset/period, capped at remaining depreciable value) posting Dr 5300 / Cr 1590 (`depreciation`, `DEP-*`); disposal removes cost and accumulated depreciation and posts proceeds plus gain/loss to 4950 (`asset_disposal`); depreciation register query by year/month | `src/Modules/Finance/Entities/FixedAssetEntities.cs`, `Persistence/FixedAssetConfiguration.cs`, `Contracts/FixedAssetContracts.cs`, `Services/FixedAssetService.cs`, `Seeding/FixedAssetSeedContributor.cs` |
| Reporting & dashboards | Materialised executive snapshot (`reporting.snapshots` key `executive`, JSONB payload) with cross-module KPIs (revenue YTD, receivable outstanding, open/credit-held sales orders, procurement spend/open POs/match exceptions, inventory value/low stock/expiring batches, production yield/open orders, machine availability/open maintenance WOs, quality pass rate/open NCMs/CAPA closure, trace units/WIP/open exceptions/scans today/duplicate rejections); on-demand recompute when missing; explicit refresh endpoint; section reports for procurement (spend by category, top vendors, PR→PO days, match exceptions, POs), inventory health (valuation, low stock, expiring/expired batches), production yield, maintenance reliability, quality Pareto, trace control tower and AR ageing; worker job `reporting-refresh` every 5 minutes (30 s initial delay) | `src/Modules/Reporting/*` (`ReportingModule.cs`, `Services/ReportingService.cs`, `Contracts/ReportingContracts.cs`, `Entities/ReportingEntities.cs`, `Persistence/ReportingConfiguration.cs`), `src/Worker/ScheduledWorker.cs` |
| IAM, GL & taxonomy | Permissions 051–061: `sales.customer.manage`, `sales.quotation.manage`, `sales.order.manage`, `sales.credit.release`, `sales.delivery.manage`, `sales.invoice.manage`, `sales.receipt.manage`, `sales.complaint.manage`, `finance.fixedasset.manage`, `reporting.read`, `reporting.refresh`; GL accounts 1200 AR, 1450 WHT receivable, 1500 PPE, 1590 accumulated depreciation, 2200 sales tax payable, 2300 customer advances, 4100 sales revenue, 4950 gain/loss on disposal, 5300 depreciation expense; tax rule `WHT1` 1%; document prefixes `QTN`, `SO`, `DN`, `SINV`, `RCPT`, `CMP`, `FA`, `DEP` | `src/Modules/Iam/Seeding/IamSeedContributor.cs`, `src/Modules/Finance/Seeding/FinanceSeedContributor.cs` |
| Migration | `20261223163234_Phase5OrderToCashFixedAssetsReporting` creates schema `sales` (13 tables), schema `assets` (2 tables incl. unique asset/period depreciation index) and schema `reporting` (1 table) | `src/Shared/Migrations/*Phase5OrderToCashFixedAssetsReporting*.cs` |
| Frontend | 7 screens in three navigation touchpoints — Sales group (Customers & Pricing, Quotations & Orders, Deliveries & Invoices, Collections & AR), Finance group (Fixed Assets) and Reports group (Executive Dashboard, Operational Reports): customer create + price upsert + exposure/statement drill-down, quotation builder and conversion, credit hold release, FIFO dispatch and VAT/WHT invoicing, AR ageing buckets, receipt capture with auto/manual allocation, complaint lifecycle, QR-tagged asset register with depreciation run/custody/capitalisation/disposal, executive KPI snapshot with refresh and module links, tabbed operational reports (procurement, inventory, production, maintenance, quality, trace, AR ageing) | `web/src/pages/{SalesCustomersPage,SalesOrdersPage,SalesFulfilmentPage,SalesCollectionsPage,FixedAssetsPage,ExecutiveDashboardPage,ReportsPage}.tsx`, `web/src/app/{router,AppShell}.tsx`, `web/src/lib/{api/client,ops}.ts` |

## 2. Seeded demo masters

- Customers: `CUST-1001` Nova Telecom LLC (credit limit 250,000, 30-day terms), `CUST-1002` Desert Site Contractors (credit limit 8,000, 30-day terms), `CUST-1003` Cash & Carry Trading (credit limit 0, advance payment terms 0 days).
- Price lists (valid 1 Jan – 31 Dec of the current year): `CUST-1001` → `ITM-7000` 1,450 · `ITM-2000` 620 · `ITM-3000` 450; `CUST-1002` → `ITM-7000` 1,450 · `ITM-2000` 640; `CUST-1003` → `ITM-7000` 1,400.
- Fixed asset: `FA-{year}-000001` "5G Test Bench Spectrum Analyser", category `equipment`, cost 18,000, useful life 60 months, salvage 3,000, monthly depreciation 250, acquired 15 January of the current year, custodian `Lab Team`, location `Lab A`.
- GL additions: 1200, 1450, 1500, 1590, 2200, 2300, 4100, 4950, 5300 and tax rule `WHT1` (1%).

## 3. Rules & formulas

| Business rule | Behaviour |
|---|---|
| Quotation pricing | A line unit price supplied on the quotation wins; otherwise the latest active price list entry for the customer and item on the quotation date (`validFrom ≤ today ≤ validTo`) is used; if neither exists the quotation is rejected with a validation error. |
| Credit control | On conversion, advance customers (`paymentTermsDays = 0`) are confirmed only when `advanceReceived ≥ subtotal`, otherwise held with `Advance payment required`. Credit customers are held when `openOrders + outstandingInvoices + subtotal > creditLimit` with `Credit limit exceeded`. Exposure counts open orders in `confirmed`, `partially_fulfilled` and `fulfilled`. |
| Credit release | `POST /sales/orders/{id}/release-credit` requires `sales.credit.release`; release notes are mandatory for the UI flow, records `releasedBy`/`releasedAt`/`releaseNotes` and confirms the order (advance customers must still cover the subtotal). |
| Dispatch | A delivery issues the remaining undelivered quantity per order line through Inventory FIFO/FEFO (`sales_dispatch`, Dr 5100 / Cr 1300) and increments `deliveredQuantity`; the order becomes `fulfilled` when all lines are fully delivered, `partially_fulfilled` otherwise. |
| Invoicing | One invoice per delivery (`Open` until paid). VAT and WHT percentages default from active tax rules `VAT15` (15%) and `WHT1` (1%). `totalAmount = subtotal + VAT − WHT` (net receivable). Journal: Dr 1200 total, Dr 1450 WHT, Cr 4100 subtotal, Cr 2200 VAT. Order becomes `invoiced` when every delivery is invoiced. |
| Receipt allocation | Automatic mode settles open invoices oldest-first (by invoice date, then invoice number) up to the receipt amount; manual mode validates each invoice belongs to the customer, is open and the allocation does not exceed its outstanding amount, and total allocations cannot exceed the receipt. Remainder stays unallocated as customer advance (Cr 2300). Invoice status: `paid` when outstanding ≤ 0.004, `partial` when paid > 0, else `open`. |
| AR ageing | Open invoices grouped by customer; age = today − invoice date in days; buckets `≤30`, `≤60`, `≤90`, `>90`; rows with no open invoices are omitted. |
| Depreciation | Monthly straight-line amount = `(purchaseCost − salvageValue) / usefulLifeMonths`, capped at `purchaseCost − salvageValue − accumulatedDepreciation`; one entry per asset per `(year, month)`; only active assets acquired on or before month end; posting requires an open fiscal period; journal Dr 5300 / Cr 1590. |
| Disposal | `gainLoss = proceeds − (purchaseCost − accumulatedDepreciation)`; journal Dr 1000 proceeds, Dr 1590 accumulated depreciation, Cr 1500 cost, and gain to Cr 4950 (loss to Dr 4950); asset becomes `disposed` and can no longer be depreciated or disposed again. |
| Executive snapshot | `GET /reporting/executive` reads the materialised snapshot and computes it on demand if absent; `POST /reporting/refresh` (permission `reporting.refresh`) recomputes and atomically upserts the JSONB payload (`INSERT … ON CONFLICT (key) DO UPDATE`) with `refreshedAt`; the worker runs `reporting-refresh` every 5 minutes (30 s after startup). |

## 4. API surface

- **Sales `/api/v1/sales`** (JWT; reads allow all `sales.*` permissions plus `finance.gl.read` and `reporting.read`): `customers` GET (`sales.customer.manage` for POST), `customers/{customerId}/exposure` GET, `customers/{customerId}/statement` GET, `price-lists` GET/POST (`sales.customer.manage`), `quotations` GET/POST and `quotations/{id}/convert` POST (`sales.quotation.manage`), `orders` GET (`?status=`), `orders/{id}` GET, `orders/{id}/release-credit` POST (`sales.credit.release`), `deliveries` GET/POST (`sales.order.manage` or `sales.delivery.manage`), `invoices` GET/POST (`sales.invoice.manage`), `receipts` GET/POST (`sales.receipt.manage`), `ar-ageing` GET, `complaints` GET/POST and `complaints/{id}/resolve` POST (`sales.complaint.manage`).
- **Fixed assets `/api/v1/finance/fixed-assets`** (read: `finance.fixedasset.manage`, `finance.gl.read` or `reporting.read`): `GET ""`, `GET /depreciation?year=&month=`, `POST ""` (capitalize), `PATCH /{id}/custody`, `POST /depreciation/run`, `POST /{id}/dispose` (writes require `finance.fixedasset.manage`).
- **Reporting `/api/v1/reporting`** (`reporting.read`; refresh requires `reporting.refresh`): `executive` GET, `refresh` POST, `procurement` GET, `inventory` GET, `production` GET, `maintenance` GET (maintenance `ReliabilityResponse`), `quality` GET (quality `QualityAnalyticsResponse`), `trace` GET (trace `ControlTowerResponse`), `ar-ageing` GET.
- New permissions 051–061: `sales.customer.manage`, `sales.quotation.manage`, `sales.order.manage`, `sales.credit.release`, `sales.delivery.manage`, `sales.invoice.manage`, `sales.receipt.manage`, `sales.complaint.manage`, `finance.fixedasset.manage`, `reporting.read`, `reporting.refresh`.

## 5. Automated tests and verification

Commands run locally on 2026-12-24:

```text
tests/Unit (Release)                                              -> 33 passed, 0 failed
tests/Integration (Release, Testcontainers PG16 + Redis 7)        -> 38 passed, 0 failed
web: pnpm typecheck && pnpm build                                 -> exit 0
OpenAPI export + openapi-typescript schema regeneration           -> exit 0
Docker images rebuilt (api, worker, nginx)                        -> exit 0
Fresh stack (down -v → up -d --no-build → seed --profile demo)    -> healthy, 14 seed contributors incl. Sales / FixedAsset
Worker reporting-refresh job                                      -> "Reporting snapshot refreshed at 2026-12-24T08:10:54Z"
web: Playwright chromium (fresh stack, 10 tests across 7 projects)-> 10 passed, 0 failed
```

Phase 5 integration coverage (`tests/Integration/Phase5OrderToCashReportingTests.cs`):

- Seeded customers `CUST-1001/1002/1003` and active price list for `CUST-1002` → `ITM-2000` 640.00.
- Quotation with blank unit price resolves 640 × 13 = 8,320 (`QTN-*`); conversion produces `SO-*` on `credit_hold` with "Credit limit exceeded"; second conversion rejected (400); exposure shows limit 8,000 / exposure 0 / available 8,000; outsider release 403; `sales.credit.release` release → `confirmed` with `releasedBy` set and reason cleared.
- Delivery from the central store dispatches 13 × `ITM-2000` via FIFO (`DN-*`, cost > 0), order becomes `fulfilled`, `sales_dispatch` journal Dr 5100 / Cr 1300 equals delivery total cost.
- Invoice posts subtotal 8,320, VAT 15% 1,248, WHT 1% 83.20, total 9,484.80 (`SINV-*`), duplicate invoice rejected (400), order becomes `invoiced`; `sales_invoice` journal Dr 1200 9,484.80, Dr 1450 83.20, Cr 4100 8,320, Cr 2200 1,248.
- AR ageing shows `CUST-1002` 0–30 bucket ≥ 9,484.80; statement lists the open invoice and outstanding total.
- Receipts: partial 5,000 auto-allocates (invoice → `partial`, outstanding 4,484.80); final 4,484.80 settles (`paid`, outstanding 0); 100 on-account receipt stays unallocated; `customer_receipt` journals posted (Dr 1000 / Cr 1200 / Cr 2300).
- Complaint logged with batch `OPENING-P3-PROD`, resolved with notes; fixed asset capitalised at 12,000 / 48 months / 1,200 salvage → monthly 225; depreciation run posts ≥ 475 with journal Dr 5300 / Cr 1590; disposal at 11,000 proceeds yields gain/loss −775 with Dr 1000 / Dr 1590 / Cr 1500 / Dr 4950 journal.
- Reporting refresh: `revenueYtd ≥ 8,320`, `inventoryValue > 0`, `traceTotalUnits ≥ 3`; RBAC checks (reporter can read executive, outsider denied).

### Playwright browser E2E (`web/e2e`)

On a freshly seeded stack, `cd web && pnpm e2e` runs 10 tests across `auth`, `approvals`, `audit`, `phase2`, `phase3`, `phase4` and `phase5` projects. `phase5.spec.ts` covers the exit demo through the UI:

- Customers & Pricing: confirms seeded customers and `CUST-1002` → `ITM-2000` price 640.00, opens the exposure panel, creates `CUST-1004` and upserts a price for `ITM-7000`.
- Quotations & Orders: builds a quotation for 13 × `ITM-2000` on `CUST-1002` (price-list pricing → `QTN-*`, 8,320.00), converts it and sees `SO-*` created on credit hold (`Credit limit exceeded`), releases the hold with finance notes (`Confirmed`) and expands the order lines.
- Deliveries & Invoices: dispatches the order from `ST-CENTRAL` (`DN-*`), posts the invoice (`SINV-*`, 9,484.80 with 1,248.00 VAT and 83.20 WHT).
- Collections & AR: AR ageing shows 9,484.80, a 5,000.00 receipt allocates and leaves 4,484.80, a 4,484.80 receipt settles the account (ageing empty state), a high-severity complaint linked to the order and batch `OPENING-P3-PROD` is logged and resolved.
- Fixed Assets: seeded spectrum analyser shows its QR tag, monthly depreciation posts 250.00 for 1 asset (`DEP-*`), a new asset is capitalised at 6,000.00 (monthly 250.00, QR tag), custody assigned to `Field Ops` / `Riyadh DC`, and disposal at 5,500.00 records a 500.00 loss.
- Reports: Executive Dashboard refreshes (`Executive snapshot refreshed at …`, Revenue YTD 8,320.00); Operational Reports tabs load procurement (spend by category, top vendors), inventory, production, maintenance, quality Pareto (`DEF-FW`), trace funnel/reconciliation and AR ageing (settled).

Screenshots written by the spec: `docs/screenshots/{phase5-customers,phase5-orders,phase5-fulfilment,phase5-collections,phase5-fixed-assets,phase5-executive-dashboard,phase5-reports}.png`.

## 6. Notes

- The worker's first `reporting-refresh` tick runs 30 s after startup; on a freshly reset stack that can precede the demo seed, so one `Trace route 'equipment-integration' was not found.` error is logged and retried at the next 5-minute tick (confirmed recovering: snapshot refreshed at 08:10:54Z). `GET /reporting/executive` also computes on demand when no snapshot exists.
- Snapshot writes use a single atomic upsert, so a worker tick and a manual/on-demand refresh can run concurrently without duplicate-key conflicts; `ReportingService` reuses `SalesService.OpenOrderStatuses` rather than duplicating the open-order status list.
- Hot paths avoid full-table lookups: sales mappers load only referenced customers/items/stores, quotation price-list resolution is a single query, the executive refresh aggregates only the inventory/expiry figures it needs, depreciation runs load only the current period's entries, and the frontend only fetches reference data (customers/items/statement) for users and modals that need it.
- `GET /sales/orders`, `deliveries` and `invoices` are capped at the latest 200 rows per list, consistent with the other modules' list endpoints.
- No git commit or push was performed; all Phase 5 changes are uncommitted on `feature/Phase-4`.
