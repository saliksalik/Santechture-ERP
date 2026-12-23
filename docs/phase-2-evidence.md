# Phase 2 Evidence — Procure-to-Pay, Inventory & General Ledger

Date: 2026-12-22 · Branch: `feature/phase-2`

This file records what Phase 2 delivers, where it lives, and the verification evidence.

## 1. Deliverables by area

| Area | Delivered | Key files |
|---|---|---|
| Finance — double-entry GL | `finance.accounts`, `fiscal_periods`, `budgets`, `tax_rules`, `journals`, `journal_lines`; posting engine validates balanced lines and open period, assigns `JE-YYYY-NNNNNN`; trial balance, journal register, budget vs actual, AP reconciliation through `IApSubledgerProvider` | `src/Modules/Finance/Entities/*`, `Persistence/*`, `Services/LedgerService.cs`, `Services/FinanceService.cs`, `Contracts/FinanceContracts.cs`, `Seeding/FinanceSeedContributor.cs` |
| Finance — controls | Period close/reopen with mandatory reason; budgets per cost centre/account; seeded COA (`1000` Cash & Bank, `1300` Inventory, `1400` Tax Input, `2100` AP Control, `2150` GRN Accrual, `2160` Landed Cost Clearing, `5100` COGS, `5200` Inventory Adjustments, `6100` Operating Expenses), 12 open periods, `VAT15` 15%, seeded budgets `CC-OPS/6100`, `CC-IT/6100`, `CC-OPS/1300` | `Services/FinanceService.cs`, `Services/LedgerService.cs` |
| Inventory — masters & ledger | Items (category, UOM/purchase UOM conversion, standard cost, price/quantity tolerances, min/max/safety stock), warehouses → stores → bins, batches, append-only `inventory.stock_ledger_entries`, transfers, cycle counts; derived on-hand by item/store/bin/batch/status | `src/Modules/Inventory/Entities/*`, `Persistence/*`, `Services/StockService.cs`, `Services/InventoryService.cs`, `Seeding/InventorySeedContributor.cs` |
| Inventory — operations | Batch/expiry receipt, FIFO/FEFO issue with GL Dr 5100 / Cr 1300, status changes (paired ledger rows), two-step transfers with scan-code validation + maker-checker (`DUTY_CONFLICT` on self-approval), cycle count → independent adjustment approval, landed-cost value adjustments, min/expiry/slow alerts, replenishment suggestions | `Services/StockService.cs`, `Services/InventoryService.cs`, `InventoryModule.cs` |
| Procurement — masters & requisitions | Vendors (+ blacklist with reason), purchase requests with mandatory attachment, budget check at submit, amount-based workflow routing (`purchase-requisition`, finance step ≥ 10,000), cancel, draft PR from replenishment suggestions + attach endpoint | `src/Modules/Procurement/Entities/*`, `Services/VendorService.cs`, `Services/BudgetGuard.cs`, `Services/RequisitionService.cs` |
| Procurement — purchase orders | PO from approved PR, local/foreign fields (currency, incoterms, LC reference, expected date), maker-checker (`purchase-order`), pre-audit gate checks (`vendor_active`, `vendor_blacklist`, `budget`, `fiscal_period`), confirm, cancel, close, printable PO document | `Services/PurchaseOrderService.cs`, `Seeding/ProcurementSeedContributor.cs` (`V-1000`, `V-2000`, `V-3000`) |
| Procurement — goods receipts & returns | Receipt against confirmed/partially received PO, over-delivery block, batch number + expiry + QC hold, stock ledger receipt, PO received progress, GRN accrual (Dr 1300 / Cr 2150), automatic re-evaluation of blocked/held invoices, return-to-vendor (`GRT`) with FIFO outbound and GL reversal | `Services/GoodsReceiptService.cs` |
| Procurement — three-way match | Invoice capture, cumulative quantity match against posted receipts, price/quantity tolerances from item master, statuses `released` / `hold` / `blocked` (`clean`, `price_variance`, `qty_variance`, `missing_receipt`), release with mandatory reason (`override`), GL posting (Dr 2150 + Dr 1400 tax / Cr 2100) | `Services/ThreeWayMatchService.cs` |
| Procurement — payments & landed cost | Payment proposals from released invoices (duplicate protection), workflow `payment-proposal`, approval required before pay, payment records (`PAY`), GL settlement Dr 2100 / Cr 1000, AP subledger provider; landed cost allocation by quantity or value with cent residual, 0-quantity stock value-adjustment rows, Dr 1300 / Cr 2160 | `Services/PaymentService.cs`, `Services/LandedCostService.cs`, `Services/ProcurementApSubledgerProvider.cs` |
| Shared platform | New permission keys (IDs 015–031) and SoD rules (`invoice.capture` vs `finance.payment.approve`, `transfer.create` vs `transfer.approve`), `RequireAnyPermission` filter, document types `GRT/TRF/CNT/PAY/PP/ISS/LC`, workflow definitions `purchase-requisition`, `purchase-order`, `payment-proposal` | `src/Modules/Iam/Seeding/IamSeedContributor.cs`, `src/Shared/Security/RequirePermissionFilter.cs`, `src/Shared/Seeding/CoreSeedContributor.cs`, `src/Modules/Workflow/Seeding/WorkflowSeedContributor.cs` |
| Migration | `20261222124310_Phase2ProcureToPayInventoryFinance` creates schemas `finance`, `inventory`, `procurement` + 23 tables/indexes/FKs and PostgreSQL triggers `trg_stock_ledger_forbid_mutation` / `trg_stock_ledger_forbid_truncate` rejecting UPDATE/DELETE/TRUNCATE (SQLSTATE 42501) | `src/Shared/Migrations/*Phase2ProcureToPayInventoryFinance.cs` |
| Frontend | 15 new screens in three navigation groups: Procurement (Vendors, Requisitions, Purchase Orders, Goods Receipts, Three-Way Match, Payment Proposals); Inventory (Stock On-hand, Stock Ledger, Transfers, Counts & Replenishment, Item & Location Masters); Finance (Finance Overview, Journals, Budgets, Accounts & Periods) | `web/src/pages/{Procurement,Inventory,Finance}*.tsx`, `web/src/components/Table.tsx`, `web/src/lib/{ops,inventory}.ts`, `web/src/app/{router,AppShell}.tsx` |

## 2. Seeded demo masters

- Accounts: `1000`, `1300`, `1400`, `2100`, `2150`, `2160`, `5100`, `5200`, `6100`; current year 12 open fiscal periods; `VAT15` 15%; budgets `CC-OPS/6100` 1,000,000, `CC-IT/6100` 500,000, `CC-OPS/1300` 800,000.
- Locations: `WH-MAIN` → `ST-CENTRAL` (`BIN-A1`, `BIN-A2`), `ST-FIELD` (`BIN-F1`).
- Items: `ITM-1000` Fiber Optic Patch Cord (12.5, ±2% price), `ITM-2000` 5G Antenna Unit (450, ±1.5%), `ITM-3000` Network Switch (320, ±2%), `ITM-4000` Site Tool Kit (150, ±2%), `ITM-5000` Laptop Dock (180, ±2%), `ITM-6000` Office Chair (85, ±3%).
- Vendors: `V-1000` Etisalat Wholesale Supplies, `V-2000` Nokia Network Partners, `V-3000` Gulf Office Trading.

## 3. Posting rules

| Business event | Debit | Credit |
|---|---|---|
| Goods receipt (`grn_accrual`) | 1300 Inventory (cost centre) | 2150 GRN Accrual |
| Vendor invoice released (`vendor_invoice`) | 2150 (subtotal, cost centre) + 1400 Tax Input | 2100 AP Control (total) |
| Payment run (`payment`) | 2100 AP Control | 1000 Cash & Bank |
| Landed cost (`landed_cost`) | 1300 Inventory (cost centre) | 2160 Landed Cost Clearing |
| Stock issue FIFO/FEFO (`stock_issue`) | 5100 Consumption (cost centre) | 1300 Inventory |
| Cycle count gain/loss (`inventory_adjustment`) | 1300 / 5200 | 5200 / 1300 |
| Return to vendor (`goods_return`) | 2150 GRN Accrual | 1300 Inventory |

Controls: budget availability = budget − posted GL actual − pending requisitions (excluding rejected workflows) − remaining open PO commitments; three-way match tolerances per item; fiscal period lock rejects postings into closed periods inside a transaction so stock ledger and GL roll back together; `getAccountBalance(2100)` must equal the sum of released unpaid invoices (`ap-reconciliation` difference 0); AP outstanding reaches 0 after payment.

## 4. API surface (all endpoints in OpenAPI, permission-protected)

- **Procurement `/api/v1/procurement`**: vendors GET/POST + `/{id}/blacklist`; purchase-requests GET/POST + `/{id}/submit|attachment|cancel` + `/from-replenishment`; budget-availability; purchase-orders GET/POST + `/{id}` + `/{id}/submit|cancel|close|pre-audit|confirm`; goods-receipts GET/POST; goods-returns GET/POST; vendor-invoices GET/POST + `/{id}` + `/{id}/release`; payment-proposals GET/POST + `/{id}/submit|pay`; payments GET; landed-costs GET/POST.
- **Inventory `/api/v1/inventory`**: items GET/POST; locations GET; warehouses/stores/bins POST; stock GET; ledger GET; issues POST; status-change POST; transfers GET/POST + `/{id}` + `/{id}/approve`; cycle-counts GET/POST + `/{id}/approve-adjustment`; alerts GET; replenishment GET.
- **Finance `/api/v1/finance`**: accounts GET/POST; tax-rules GET/POST; periods GET + `/{id}/close|reopen`; budgets GET/POST; budget-vs-actual GET; journals GET; trial-balance GET; ap-reconciliation GET.
- New permissions: `procurement.vendor.read`, `procurement.pr.create`, `procurement.po.confirm`, `procurement.invoice.capture`, `procurement.invoice.release`, `inventory.master.manage`, `inventory.stock.read`, `inventory.stock.issue`, `inventory.transfer.create`, `inventory.transfer.approve`, `inventory.count.manage`, `inventory.count.approve`, `finance.coa.manage`, `finance.period.manage`, `finance.budget.manage`, `finance.gl.read`, `finance.payment.approve`.

## 5. Automated tests and verification

Commands run locally on 2026-12-22:

```text
dotnet build src/Santechture.sln -c Release                      -> 0 warnings, 0 errors
tests/Unit (Release)                                             -> 33 passed, 0 failed
tests/Integration (Release, Testcontainers PG16 + Redis 7)       -> 35 passed, 0 failed
web: pnpm typecheck && pnpm build                                -> exit 0
scripts/gen-api.sh (OpenAPI export + openapi-typescript)         -> exit 0
Fresh stack (down -v → up -d --wait → seed --profile demo)       -> healthy
web: Playwright chromium (fresh stack, 6 tests)                  -> 6 passed, 0 failed
```

Phase 2 integration coverage (`tests/Integration/Phase2ProcureToPayTests.cs`):

- Budget availability and budget block on requisition submit; mandatory attachment; maker-checker self-approval `DUTY_CONFLICT`; workflow approval; PR → PO conversion; vendor blacklist validation; PO pre-audit gate and confirmation.
- Invoice captured before receipt blocked (`missing_receipt`) and release rejected; partial GRN, over-delivery block, balance GRN; automatic clean release of the blocked invoice after receipts; append-only trigger rejects UPDATE/DELETE/TRUNCATE with SQLSTATE 42501.
- Landed cost allocated by quantity (sum 100.00, fiber share 90.91) and added to stock value; price variance hold (`2.00`) and release-with-reason override; quantity variance hold; AP reconciliation equals 1238.55 and difference 0.
- Payment proposal duplicate protection, approval required before pay, payment records `PAY-*`, invoices paid, AP reconciliation 0/0; GL journals balanced; trial balance balanced with expected account balances.
- FEFO issue consumes earliest expiry then FIFO layer and posts GL; status change to `qc_hold`; transfer scan mismatch rejected, self-approval `DUTY_CONFLICT`, approval moves stock; cycle count system 8 vs counted 7, self-approval blocked, adjustment posts and batch quantity becomes 7.
- Replenishment suggestions, min-stock alert, draft PR from replenishment blocked without attachment, attached and approved; finance masters (accounts, tax rules, budgets), permission denial, period close requiring reason, posting into closed period rejected with stock rolled back, reopen restores posting.
- Ledger engine rejects unbalanced journals, unknown accounts, and double-sided lines.

### Playwright browser E2E (`web/e2e`)

On a freshly seeded stack, `cd web && pnpm e2e` runs 6 tests across `auth`, `approvals`, `audit` and `phase2` projects:

- `phase2.spec.ts` — admin views vendors, creates a requisition with attachment and submits it; second user approves it in Approvals Inbox; admin converts it to a PO, second user approves PO, admin runs pre-audit gate and confirms; posts a goods receipt (batch/expiry/QC capture); captures a VAT 15% vendor invoice that matches clean and releases automatically; confirms live stock on-hand (ITM-1000, batch B-E2E-01, 20 EA, 250.00), balanced trial balance and reconciled AP, and the stock ledger row (`GRN`, `+20`).

Screenshots written by the specs: `docs/screenshots/{dashboard,login-mfa,approvals-inbox,audit-verified,phase2-requisitions,phase2-purchase-orders,phase2-three-way-match,phase2-stock-onhand,phase2-finance-overview}.png`.
