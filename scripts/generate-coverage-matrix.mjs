// Generates docs/requirements-baseline.csv (361 rows) and docs/coverage-matrix.csv (361 rows)
// from the audited requirements baseline mapping in the project guide (Appendix A).
// Family totals are asserted against the guide's published numbers (146 Built / 88 Partial / 127 Out).
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const baselinePath = path.join(root, "docs", "requirements-baseline.csv");
const matrixPath = path.join(root, "docs", "coverage-matrix.csv");

const MANDATORY = "Mandatory";
const IMPORTANT = "Important";
const DESIRABLE = "Desirable";
const TBD = "TBD";

// Guide family targets: { family, ids, built, partial, out }
const FAMILIES = {
  ERP: { prefix: "ERP-F", ids: range(1, 120), built: 64, partial: 45, out: 11 },
  TT: { prefix: "TT-F", ids: range(1, 43), built: 24, partial: 15, out: 4 },
  TECH: { prefix: "TECH", ids: range(1, 81).filter((n) => ![13, 42, 43, 44, 45, 46, 49, 60].includes(n)), built: 20, partial: 14, out: 39 },
  SEC: { prefix: "SEC", ids: range(1, 80).filter((n) => ![22, 24, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 42, 43, 44, 45, 46, 47, 48, 49, 50, 54, 55, 56, 57, 58, 59, 60].includes(n)), built: 26, partial: 9, out: 12 },
  QM: { prefix: "QM", ids: range(1, 78), built: 12, partial: 5, out: 61 },
};

function range(from, to) {
  return Array.from({ length: to - from + 1 }, (_, index) => from + index);
}

// Per-ID mapping: status, area, subCategory, statement, evidence (Built) or note (Partial/Out).
// area/subCategory/statement are condensed from the guide's Appendix A theme ranges.
const M = {};

function add(prefix, id, status, area, sub, statement, evidence) {
  M[`${prefix}-${String(id).padStart(3, "0")}`] = { status, area, sub, statement, evidence };
}

// ---------- ERP Functional ----------
add("ERP-F", 1, "Out", "Enterprise", "Multi-legal-entity consolidation", "Multi-company consolidation requires an enterprise multi-entity model.", "Single-entity reference build; consolidation documented, no schema");
add("ERP-F", 2, "Built", "Enterprise", "Security roles", "Least-privilege permission catalogue with role administration.", "integration: Iam tests; e2e: auth.spec.ts");
add("ERP-F", 3, "Built", "Enterprise", "Generic workflow engine", "Versioned JSON definitions, parallel/conditional steps, delegation, escalation.", "integration: WorkflowTests; e2e: approvals.spec.ts");
add("ERP-F", 4, "Out", "Enterprise", "Master-data governance tooling", "Governance workflow tooling for master data.", "Out of scope: master-data governance tooling");
add("ERP-F", 5, "Built", "Enterprise", "Auditability", "Hash-chained append-only audit with before/after diffs and verify endpoint.", "integration: AuditTests; e2e: audit.spec.ts");
add("ERP-F", 6, "Built", "Procure to Pay", "Purchase requisitions", "Draft PR with mandatory attachment, budget check and amount-based workflow.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 7, "Built", "Procure to Pay", "Requisition attachments", "Attachment reference required before submission; changed only on draft/rejected.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 8, "Built", "Procure to Pay", "Requisition approval", "PR approval through the maker-checker workflow engine.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 9, "Built", "Procure to Pay", "Purchase orders", "PO created from approved PR with local/foreign fields.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 10, "Out", "Procure to Pay", "Government e-procurement portal", "External government portal integration (baseline TBD).", "External portal integration; documented, not built");
add("ERP-F", 11, "Built", "Procure to Pay", "Vendor master", "Vendor master with category, tax number and blacklist flag.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 12, "Built", "Procure to Pay", "Goods receipt", "Receipt against PO lines with batch/expiry/QC hold; over-delivery block.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 13, "Built", "Procure to Pay", "Goods receipt posting", "GRN posts stock ledger and accrual journal (Dr 1300 / Cr 2150).", "integration: Phase2ProcureToPayTests");
add("ERP-F", 14, "Partial", "Procure to Pay", "LC & remittance", "Letters of credit and remittance handling.", "Local/foreign fields exist; LC/remittance workflow not built");
add("ERP-F", 15, "Built", "Procure to Pay", "Landed cost", "Freight/duty allocation by quantity or value with cent residual.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 16, "Built", "Procure to Pay", "Three-way match", "PO/GRN/invoice match with tolerances, hold and release-with-reason.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 17, "Built", "Procure to Pay", "Vendor invoices", "Invoice capture with VAT and GL posting (Dr 2150 + Dr 1400 / Cr 2100).", "integration: Phase2ProcureToPayTests");
add("ERP-F", 18, "Built", "Procure to Pay", "Payments", "Payment proposals through maker-checker; payment records and GL settlement.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 19, "Built", "Inventory", "Stock masters", "Items, warehouses, stores, bins, batches and UOM conversion.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 20, "Built", "Inventory", "Warehouse hierarchy", "Warehouse -> store -> bin hierarchy with ownership validation.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 21, "Partial", "Inventory", "Kit BOM completeness", "Kit completeness check at kitting.", "Pack/consume hierarchy built; BOM completeness check not enforced");
add("ERP-F", 22, "Partial", "Inventory", "Secured WIP", "Secured-material WIP tracking.", "WIP stock status exists; secured-material rules not enforced");
add("ERP-F", 23, "Built", "Inventory", "Batch & lot control", "Batches with expiry; FIFO/FEFO layer consumption.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 24, "Partial", "Inventory", "Serialised stock", "Serial-level tracking for items.", "Serialisation lives in Trace units; item-level serial stock partial");
add("ERP-F", 25, "Built", "Inventory", "Stock ledger", "Append-only ledger with immutability triggers and drill-down.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 26, "Built", "Inventory", "Issue rules", "FIFO/FEFO issue with GL posting (Dr 5100 / Cr 1300).", "integration: ErpBusinessRuleTests");
add("ERP-F", 27, "Built", "Inventory", "Stock transfers", "Two-step transfers with scan validation and maker-checker.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 28, "Built", "Inventory", "Cycle counts", "Count vs system variance with independent adjustment approval.", "integration: ErpBusinessRuleTests");
add("ERP-F", 29, "Partial", "Inventory", "Environmental holds", "Environment-triggered stock holds.", "Installation/documentation holds exist in Trace; environmental triggers not built");
add("ERP-F", 30, "Partial", "Inventory", "Stock alerts", "Min/expiry/slow-moving alerts and replenishment suggestions.", "Alerts and suggestions exist; no scheduled worker job for them");
add("ERP-F", 31, "Built", "Sales", "Customer master", "Customer master with credit limit and payment terms.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 32, "Partial", "Sales", "Quotations", "Quotation to order with price-list resolution.", "Built and tested; solution-design approval step not modelled");
add("ERP-F", 33, "Built", "Sales", "Credit control", "Advance prepayment and credit-limit hold with finance release.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 34, "Partial", "Sales", "Solution design approval", "Approval step for engineered solution designs.", "Quotation workflow exists; dedicated design approval partial");
add("ERP-F", 35, "Partial", "Sales", "Work orders", "Field work orders linked to sales.", "No field work-order entity; production/MWO orders exist");
add("ERP-F", 36, "Built", "Sales", "Deliveries", "Delivery notes dispatch remaining quantities via FIFO (COGS).", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 37, "Built", "Sales", "Sales invoices", "Invoices with VAT/WHT rules and AR posting.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 38, "Built", "Sales", "Customer receipts", "Receipts with oldest-first or manual allocation; advances (Cr 2300).", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 39, "Built", "Sales", "Complaints", "Complaint log linked to customer/order/batch with resolution.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 40, "Built", "Production", "BOM & routing", "Multi-level BOMs, routing operations, work centres, scrap allowance.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 41, "Partial", "Production", "Annual production plan", "Annual production planning.", "MRP-lite exists; annual plan not built");
add("ERP-F", 42, "Built", "Production", "Production orders", "Lifecycle planned -> released -> in_progress -> received -> closed.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 43, "Built", "Production", "WIP posting", "Material issue to WIP (Dr 1410 / Cr 1300) and output receipt (Dr 1310).", "integration: Phase3ProductionMaintenanceTests");
add("ERP-F", 44, "Built", "Production", "Yield & scrap", "Good/scrap capture and yield variance.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 45, "Built", "Production", "Work-centre feedback", "MES-lite postback records good/reject counts and downtime.", "integration: Phase3ProductionMaintenanceTests");
add("ERP-F", 46, "Built", "Production", "MRP planner", "Multi-level explosion netted against stock and open POs.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 47, "Partial", "Production", "Subcontracting", "Outside-processing (OSP) extensibility.", "Documented extension point; not built");
add("ERP-F", 48, "Built", "Maintenance", "Asset hierarchy", "Region -> site -> tower -> shelter -> equipment -> component.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 49, "Built", "Maintenance", "Work orders", "Corrective/preventive/breakdown/calibration lifecycle.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 50, "Built", "Maintenance", "Preventive schedules", "Recurring PM schedules with worker generation.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 51, "Partial", "Maintenance", "Mobile maintenance", "Mobile work-order execution.", "Web screens only; mobile client not built");
add("ERP-F", 52, "Built", "Maintenance", "RCA enforcement", "Breakdown closure requires failure code, cause code and RCA text.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 53, "Partial", "Maintenance", "CBM-lite", "Threshold sensor ingestion with auto corrective work orders.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 54, "Built", "Finance", "Chart of accounts", "Seeded COA with GL account catalogue.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 55, "Built", "Finance", "Period close", "Fiscal period close/reopen with mandatory reason.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 56, "Built", "Finance", "AP invoice workflow", "Vendor invoice capture, match and release workflow.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 57, "Partial", "Finance", "Bank reconciliation", "Bank statement reconciliation.", "Not built; documented");
add("ERP-F", 58, "Partial", "Finance", "LC & guarantees", "Letters of credit and bank guarantees.", "Not built; documented");
add("ERP-F", 59, "Partial", "Finance", "Customer credit", "Credit limits with finance release of held orders.", "Covered by ERP-F-033 credit control; standalone credit-limit report partial");
add("ERP-F", 60, "Built", "Finance", "Product costing", "Standard cost roll-up and variance decomposition.", "integration: Phase3ProductionMaintenanceTests; e2e: phase3.spec.ts");
add("ERP-F", 61, "Built", "Finance", "Budgets", "Budgets per cost centre/account with budget-vs-actual.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 62, "Partial", "Finance", "Tax compliance", "Sales VAT/WHT rules.", "VAT15/WHT1 rules built; full tax engine out of scope");
add("ERP-F", 63, "Partial", "Finance", "Investment records", "Capital investment records.", "Not built; documented");
add("ERP-F", 64, "Out", "HR", "Basic HR", "Basic HR module.", "Out of scope: HR/HCM roadmap");
add("ERP-F", 65, "Out", "HR", "Native integration", "Native HR integration.", "Out of scope: HR/HCM roadmap");
add("ERP-F", 66, "Out", "HR", "Future HR modules", "Recruitment and compensation modules.", "Out of scope: HR/HCM roadmap");
add("ERP-F", 67, "Out", "Analytics", "Standard reporting", "Standard report suite.", "Out of scope: BI report builder with scheduled email delivery");
add("ERP-F", 68, "Partial", "Analytics", "Dashboards", "Dashboard suite.", "Operational dashboard suite shipped in Reporting; BI dashboard builder out of scope");
add("ERP-F", 69, "Out", "Analytics", "Scheduling", "Scheduled report delivery.", "Out of scope: BI report builder with scheduled email delivery");
add("ERP-F", 70, "Out", "Analytics", "Ad-hoc analysis", "Ad-hoc BI analysis.", "Out of scope: BI report builder");
add("ERP-F", 71, "Built", "Fixed Assets", "Asset master", "Asset register with cost, life and salvage.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 72, "Partial", "Fixed Assets", "Capitalisation", "Capitalisation from PO/GRN references.", "Asset register creation built; automatic capitalisation from PO/GRN references partial");
add("ERP-F", 73, "Partial", "Fixed Assets", "CWIP", "Capital work in progress.", "Not built; documented");
add("ERP-F", 74, "Built", "Fixed Assets", "Classification", "Asset category classification.", "integration: Phase5OrderToCashReportingTests");
add("ERP-F", 75, "Built", "Fixed Assets", "Depreciation", "Straight-line monthly run posting Dr 5300 / Cr 1590.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 76, "Partial", "Fixed Assets", "Multiple books", "Multiple depreciation books.", "Not built; documented");
add("ERP-F", 77, "Built", "Fixed Assets", "Asset transfers", "Custody reassignment.", "integration: Phase5OrderToCashReportingTests");
add("ERP-F", 78, "Partial", "Fixed Assets", "Physical verification", "Physical asset verification.", "Not built; documented");
add("ERP-F", 79, "Built", "Fixed Assets", "Asset tagging", "QR asset tags with payload FA|assetNo|date|cost.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 80, "Partial", "Fixed Assets", "Maintenance linkage", "Asset linkage to maintenance records.", "Asset register exists; CMMS linkage partial");
add("ERP-F", 81, "Partial", "Fixed Assets", "Revaluation", "Asset revaluation.", "Not built; documented");
add("ERP-F", 82, "Built", "Fixed Assets", "Disposal", "Disposal with gain/loss posting (Cr/Dr 4950).", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 83, "Partial", "Fixed Assets", "Leases", "Lease accounting.", "Not built; documented");
add("ERP-F", 84, "Partial", "Fixed Assets", "Insurance", "Asset insurance records.", "Not built; documented");
add("ERP-F", 85, "Built", "Fixed Assets", "Custody", "Custodian and location assignment.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 86, "Partial", "Fixed Assets", "Budget linkage", "Asset budget linkage.", "Not built; documented");
add("ERP-F", 87, "Partial", "Fixed Assets", "Asset reporting", "Asset accounting reports.", "Depreciation register exists; full reporting partial");
add("ERP-F", 88, "Partial", "Fixed Assets", "Data migration", "Asset data migration tooling.", "Not built; documented");
add("ERP-F", 89, "Partial", "Fixed Assets", "Asset approvals", "Asset transaction approvals.", "Not built; documented");
add("ERP-F", 90, "Partial", "Fixed Assets", "Asset accounting", "Full asset accounting.", "Core postings built; full treatment partial");
add("ERP-F", 91, "Built", "Finance", "Ledger architecture", "Double-entry ledger with balanced-journal assertion.", "integration: Phase2ProcureToPayTests; ErpBusinessRuleTests");
add("ERP-F", 92, "Partial", "Finance", "Multi-entity accounting", "Multi-legal-entity accounting.", "Single-entity design; multi-entity documented");
add("ERP-F", 93, "Built", "Finance", "Journal processing", "Journal register with source drill-down.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 94, "Built", "Finance", "Posting controls", "Balanced lines, open-period requirement, immutability via append-only conventions.", "integration: ErpBusinessRuleTests");
add("ERP-F", 95, "Built", "Finance", "Sub-ledger integration", "AP subledger reconciliation against GL.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 96, "Built", "Finance", "Reconciliation", "GL vs AP subledger reconciliation report.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 97, "Partial", "Finance", "Period closing", "Month/year period close with reason.", "Covered by ERP-F-055 month close; year-end close run partial");
add("ERP-F", 98, "Partial", "Finance", "Financial statements", "P&L and balance sheet statements.", "Trial balance built; formal statements partial");
add("ERP-F", 99, "Partial", "Finance", "Budgetary accounting", "Budgets with actuals and utilisation.", "Budget vs actual built; formal budgetary-accounting treatments partial");
add("ERP-F", 100, "Partial", "Finance", "Audit drill-down", "GL audit drill-down.", "Audit Explorer covers entities; GL-specific drill-down partial");
add("ERP-F", 101, "Built", "Finance", "Invoice capture", "Supplier invoice capture.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 102, "Built", "Finance", "Three-way matching", "PO/GRN/invoice quantity and price matching.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 103, "Partial", "Finance", "Two-way matching", "PO/invoice matching.", "Three-way match built; two-way-only matching not exposed");
add("ERP-F", 104, "Partial", "Finance", "Non-PO invoices", "Invoices without a purchase order.", "Not built; documented");
add("ERP-F", 105, "Built", "Finance", "Payment proposals", "Proposals from released invoices with duplicate protection.", "integration: Phase2ProcureToPayTests");
add("ERP-F", 106, "Built", "Finance", "Payment approval", "Maker-checker approval before payment.", "integration: Phase2ProcureToPayTests; e2e: phase2.spec.ts");
add("ERP-F", 107, "Partial", "Finance", "Foreign payments", "FX and LC payments.", "Currency field exists; FX/LC execution not built");
add("ERP-F", 108, "Partial", "Finance", "Withholding tax", "AP withholding tax.", "Sales WHT built; AP WHT not built");
add("ERP-F", 109, "Partial", "Finance", "Vendor ageing", "AP ageing buckets.", "Not built; documented");
add("ERP-F", 110, "Built", "Finance", "Payment execution", "Payment records with GL settlement (Dr 2100 / Cr 1000).", "integration: Phase2ProcureToPayTests");
add("ERP-F", 111, "Built", "Finance", "Customer billing", "Sales invoices with tax rules.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 112, "Partial", "Finance", "Revenue recognition", "Revenue recognition rules.", "Invoice-based revenue; recognition rules not built");
add("ERP-F", 113, "Built", "Finance", "Customer receipts", "Receipts with allocation journals (Dr 1000 / Cr 1200 / Cr 2300).", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 114, "Built", "Finance", "Advances", "Customer advances held as liability.", "integration: Phase5OrderToCashReportingTests");
add("ERP-F", 115, "Built", "Finance", "Credit control", "Credit limit enforcement and finance release.", "integration: Phase5OrderToCashReportingTests");
add("ERP-F", 116, "Built", "Finance", "AR ageing", "Ageing buckets 0-30/31-60/61-90/90+.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("ERP-F", 117, "Out", "Finance", "Statement AR-GL drill-down", "AR-GL drill-down beyond customer statement.", "Out of scope: AR-GL drill-down beyond the customer statement");
add("ERP-F", 118, "Out", "Finance", "Customer tax engine", "Full customer-side tax engine.", "Out of scope: full customer-side tax engine (system posts VAT/WHT rules)");
add("ERP-F", 119, "Partial", "Finance", "Disputes", "AR dispute management.", "Complaint log built; dispute workflow partial");
add("ERP-F", 120, "Partial", "Finance", "AR close", "AR close controls.", "AR ageing and receipts built; formal AR close run not built");

// ---------- Track & Trace ----------
add("TT-F", 1, "Partial", "Trace", "Traceability scope", "End-to-end traceability scope.", "Route/unit model built; scope governance partial");
add("TT-F", 2, "Partial", "Trace", "Traceability levels", "Hierarchy levels of traceability.", "Carton/device/kit/crate/pallet/asset built; site-level partial");
add("TT-F", 3, "Built", "Trace", "Unique identity", "Unique serial identity with check character.", "integration: Phase4TraceQualityTests");
add("TT-F", 4, "Built", "Trace", "Chain of custody", "Append-only scan events with actor and device.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 5, "Built", "Trace", "Central store receiving", "Supplier carton receipt with declared vs counted validation.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 6, "Built", "Trace", "Internal labelling", "QR labels with serial payload; reprint requires reason.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 7, "Built", "Trace", "Counting validation", "Count vs declared discrepancy exception.", "integration: Phase4TraceQualityTests");
add("TT-F", 8, "Partial", "Trace", "Staging areas", "Staging locations between areas.", "Stage model exists; dedicated staging-area entity partial");
add("TT-F", 9, "Built", "Trace", "Kitting", "Parent-child assembly at kitting with pack/consume.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 10, "Built", "Trace", "QR label options", "QR/barcode label rendering.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 11, "Partial", "Trace", "Label verification", "Label verification workflows.", "Check character validates payload; workflow partial");
add("TT-F", 12, "Built", "Trace", "Human-readable data", "Human-readable serial payload T1|type|year|seq|check.", "integration: Phase4TraceQualityTests");
add("TT-F", 13, "Partial", "Trace", "Flow anomaly", "Flow anomaly rules.", "Out-of-sequence guard exists; anomaly analytics partial");
add("TT-F", 14, "Built", "Trace", "Gate-out capture", "Dispatch stage out capture.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 15, "Built", "Trace", "Delivery confirmation", "Delivery confirmation at dispatch.", "integration: Phase4TraceQualityTests");
add("TT-F", 16, "Built", "Trace", "Installation hold", "Installation holds block movement until released.", "integration: Phase4TraceQualityTests");
add("TT-F", 17, "Built", "Trace", "Crew assignment", "Site installation stage capture.", "integration: Phase4TraceQualityTests");
add("TT-F", 18, "Partial", "Trace", "Installation evidence", "Installation evidence attachments.", "Stage capture built; evidence attachments partial");
add("TT-F", 19, "Built", "Trace", "Testing stage", "Testing & commissioning stage capture.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 20, "Partial", "Trace", "Technician sign-off", "Technician sign-off on inspections.", "Inspection records carry actor; formal sign-off partial");
add("TT-F", 21, "Built", "Trace", "Inspection capture", "Stage inspections with checklists and dispositions.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 22, "Partial", "Trace", "Device serial mapping", "Device serial mapping.", "Serial payload maps type/year/seq; mapping report partial");
add("TT-F", 23, "Built", "Trace", "Serial pattern", "Serial pattern master per unit type.", "integration: Phase4TraceQualityTests");
add("TT-F", 24, "Partial", "Trace", "Asset-tag status", "Asset-tag status reporting.", "AST serials derived at ACCEPTANCE; status reporting partial");
add("TT-F", 25, "Built", "Trace", "Crating", "Crate-level packing with hierarchy validation.", "integration: Phase4TraceQualityTests");
add("TT-F", 26, "Built", "Trace", "Packing validation", "Pack/unpack hierarchy with cascading stage movement.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 27, "Partial", "Trace", "Barcode-damaged challenge", "Damaged barcode challenge flow.", "Crate re-labelling exists; full challenge flow partial");
add("TT-F", 28, "Built", "Trace", "Decommission / RMA", "Governed decommission with witness and approver.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 29, "Built", "Trace", "Process reconciliation", "Stage reconciliation in - out - wip = 0.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 30, "Built", "Trace", "Duplicate scanning", "Duplicate scans rejected by unique index (409).", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 31, "Built", "Trace", "Manual override", "MFA step-up + reason + second approver overrides.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 32, "Built", "Trace", "Device registry/API", "Device API-key contract with idempotency.", "integration: Phase4TraceQualityTests; tools/scan-sim");
add("TT-F", 33, "Partial", "Trace", "Device connectors", "Real PLC/device connectors.", "API contract exists; real hardware connectors out of scope");
add("TT-F", 34, "Partial", "Trace", "OEE metrics", "OEE-lite computation.", "OEE-lite built; full OEE partial");
add("TT-F", 35, "Partial", "Trace", "Downtime reasons", "Downtime reason capture.", "Downtime minutes captured; reason taxonomy partial");
add("TT-F", 36, "Out", "Trace", "CBM sensor monitoring", "Vibration/current/pressure sensor monitoring.", "Requires equipment sensors and historian; design note only");
add("TT-F", 37, "Out", "Trace", "CBM alerts & workflow", "Sensor alerts and workflow.", "Requires equipment sensors and historian; design note only");
add("TT-F", 38, "Out", "Trace", "CBM historian", "Sensor data historian.", "Requires equipment sensors and historian; design note only");
add("TT-F", 39, "Built", "Trace", "Traceability reports", "Control Tower and Explorer reports.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("TT-F", 40, "Partial", "Trace", "Role dashboards", "Role-specific dashboards.", "Reporting module dashboards built; trace-role specific partial");
add("TT-F", 41, "Built", "Trace", "User management", "Trace roles and permissions.", "integration: Phase4TraceQualityTests");
add("TT-F", 42, "Partial", "Trace", "Data retention", "Evidence retention policy and purge.", "Audit retention policy documented; purge job not built");
add("TT-F", 43, "Out", "Trace", "Additional telemetry", "Additional telemetry sources.", "Out of scope: additional telemetry sources beyond the equipment route");

// ---------- Technical ----------
add("TECH", 1, "Built", "Platform", "On-premise deployment", "Single-host Docker Compose deployment.", "scripts/up.sh; deploy/docker-compose.yml");
add("TECH", 2, "Out", "Platform", "High availability", "HA cluster deployment.", "Out of scope: HA clustering and DR site");
add("TECH", 3, "Out", "Platform", "Horizontal scalability", "Horizontal scale-out.", "Out of scope for single-host reference build");
add("TECH", 4, "Out", "Platform", "Version support", "Supported-version policy.", "Documented in release notes; support matrix out of scope");
add("TECH", 5, "Built", "Platform", "Latest stable version", "Latest stable .NET 10 stack.", "Directory.Build.props; ci.yml");
add("TECH", 6, "Built", "Platform", "API-first", "Versioned REST API with OpenAPI.", "src/Api/Program.cs; CI OpenAPI export");
add("TECH", 7, "Built", "Platform", "Protocols", "JSON over HTTPS at the edge.", "deploy/nginx/nginx.conf");
add("TECH", 8, "Built", "Platform", "Error handling", "ProblemDetails with stable codes and correlation IDs.", "src/Api/Infrastructure; Phase6HardeningTests");
add("TECH", 9, "Built", "Platform", "Data migration", "EF Core additive migrations per module.", "src/Shared/Migrations");
add("TECH", 10, "Partial", "Platform", "Data archival", "Partition detach and archival.", "Designed in guide Section 08; not implemented");
add("TECH", 11, "Built", "Platform", "Reporting layer", "Cross-module reporting APIs.", "integration: Phase5OrderToCashReportingTests; e2e: phase5.spec.ts");
add("TECH", 12, "Out", "Platform", "Reporting response time", "Reporting SLA response times.", "No measured reporting SLA; out of scope for demo scale");
add("TECH", 14, "Built", "Platform", "Monitoring", "OpenTelemetry to Prometheus and Grafana.", "deploy/observability; src/Api/Program.cs");
add("TECH", 15, "Built", "Platform", "Backup/restore", "pg_dump backup with rotation and restore drill scripts.", "scripts/backup.sh; scripts/restore-drill.sh");
add("TECH", 16, "Out", "Platform", "DR readiness", "Disaster-recovery site.", "Out of scope: DR site");
add("TECH", 17, "Built", "Platform", "Documentation", "README, runbook, ADRs, OpenAPI.", "docs/; README.md");
add("TECH", 18, "Built", "Platform", "Testing", "Unit, integration, E2E and load tooling.", "tests/; web/e2e; tools/k6");
add("TECH", 19, "Out", "Delivery", "Hypercare", "Post-go-live hypercare period.", "Organisational commitment; out of scope");
add("TECH", 20, "Out", "Delivery", "SLA", "Support SLA.", "Organisational commitment; out of scope");
add("TECH", 21, "Out", "Delivery", "Role-based training", "Role-based training curricula.", "Organisational commitment; out of scope");
add("TECH", 22, "Built", "Delivery", "Allowed framework", "Approved framework stack.", "Directory.Build.props; Directory.Packages.props");
add("TECH", 23, "Out", "Delivery", "Source escrow", "Source-code escrow.", "Organisational commitment; out of scope");
for (const id of [24, 25]) { add("TECH", id, "Partial", "Platform", "Integration", "Integration requirement (second baseline block).", "Mapped to the same artefacts as the first block"); }
for (const id of range(26, 41)) { add("TECH", id, "Out", "Platform", "Integration", "Integration requirement (second baseline block).", "Mapped to the same artefacts as the first block"); }
add("TECH", 47, "Out", "Platform", "Industrial hardware", "Machine-speed integration.", "Out of scope: machine-speed industrial integration");
add("TECH", 48, "Out", "Platform", "Edge architecture", "Edge gateway architecture.", "Out of scope in v1.0; v1.4 roadmap item");
add("TECH", 50, "Out", "Platform", "No machine damage", "Machine-damage avoidance.", "Out of scope: requires plant equipment");
add("TECH", 51, "Out", "Platform", "HA architecture", "HA deployment architecture.", "Out of scope: HA architecture");
add("TECH", 52, "Out", "Platform", "Database cluster", "Database clustering.", "Out of scope: database cluster");
add("TECH", 53, "Out", "Platform", "DR architecture", "DR architecture.", "Out of scope: DR architecture");
add("TECH", 54, "Partial", "Platform", "Online backup", "Online backup.", "Nightly dump built; WAL archiving documented, not configured");
add("TECH", 55, "Out", "Platform", "Administration tools", "Administration tooling.", "Out of scope: enterprise administration tools");
add("TECH", 56, "Out", "Platform", "Enterprise support", "Enterprise support.", "Out of scope: enterprise support");
add("TECH", 57, "Built", "Platform", "Licensing", "Dependency licensing.", "docs/oss-inventory.md; central package management");
add("TECH", 58, "Out", "Platform", "Licence ownership", "Licence ownership transfer.", "Contractual artefact; out of scope");
add("TECH", 59, "Partial", "Platform", "File exchange", "Managed file exchange channel.", "Authenticated API and attachments exist; managed channel documented");
add("TECH", 61, "Built", "Platform", "Docker host", "Any Docker host deployment.", "deploy/docker-compose.yml; ci.yml images job");
add("TECH", 62, "Built", "Platform", "Virtualisation compatibility", "VM compatibility.", "Container images on any Docker host");
add("TECH", 63, "Out", "Platform", "Horizontal scalability", "Horizontal scale-out (Important).", "Out of the single-host scope");
add("TECH", 64, "Built", "Platform", "Browser compatibility", "Evergreen browser support.", "web/e2e Playwright Chromium");
add("TECH", 65, "Partial", "Performance", "Availability target", "Availability target measurement.", "Measured at demo scale; 100-user proof is v1.3 roadmap");
add("TECH", 66, "Partial", "Performance", "Concurrent users", "Concurrent user volume.", "Measured at demo scale; 100-user proof is v1.3 roadmap");
add("TECH", 67, "Partial", "Performance", "Transaction volume", "Transaction volume proof.", "Measured at demo scale; 10k txn/hr proof out of scope");
add("TECH", 68, "Partial", "Performance", "Login response", "Login response time.", "Not separately measured; demo scale");
add("TECH", 69, "Partial", "Performance", "Reporting response", "Reporting response time.", "Not separately measured; demo scale");
add("TECH", 70, "Partial", "Performance", "Data-growth tolerance", "Data growth tolerance.", "Partitioning designed; not proven");
add("TECH", 71, "Partial", "Performance", "Capacity thresholds", "Capacity threshold evidence.", "Not measured; demo scale");
add("TECH", 72, "Built", "Delivery", "Implementation methodology", "Phased delivery methodology.", "Guide Section 07; git history per phase");
add("TECH", 73, "Out", "Delivery", "Project team", "Project team structure.", "One developer with an AI pair; organisational item out of scope");
add("TECH", 74, "Built", "Delivery", "Source handover", "Source and documentation handover.", "GitHub repository; guide; runbook");
add("TECH", 75, "Partial", "Training", "Technical training", "Technical/admin training corpus.", "README, guide and runbook form the corpus; sessions organisational");
add("TECH", 76, "Out", "Training", "Functional training", "Functional training sessions.", "Organisational commitment; out of scope");
add("TECH", 77, "Out", "Support", "Support period", "Support period commitment.", "Out of scope: commercial commitment");
add("TECH", 78, "Out", "Support", "Resident engineer", "Resident engineer (Important).", "Out of scope: commercial commitment");
add("TECH", 79, "Built", "Assurance", "Documentation deliverables", "Documentation deliverable set.", "docs/; README.md");
add("TECH", 80, "Partial", "Assurance", "Acceptance testing", "Acceptance testing.", "DoD gates defined; formal acceptance run partial");
add("TECH", 81, "Built", "Assurance", "Rollback and mock runs", "Rollback procedure and mock runs.", "docs/runbook.md rollback procedure");

// ---------- Security ----------
add("SEC", 1, "Out", "Identity", "AD integration", "Active Directory integration.", "Out of scope: local accounts with Argon2id stand in");
add("SEC", 2, "Built", "Identity", "RBAC", "Role-based access control.", "integration: Iam tests; e2e: auth.spec.ts");
add("SEC", 3, "Built", "Identity", "MFA", "TOTP MFA and step-up.", "integration: IamMfaTests; e2e: auth.spec.ts");
add("SEC", 4, "Built", "Identity", "Privileged access", "Step-up for privileged actions.", "integration: Iam tests; Phase6HardeningTests");
add("SEC", 5, "Built", "Identity", "Session security", "Session timeouts, concurrency cap, revocation.", "integration: IamAuthTests; Sessions screen");
add("SEC", 6, "Partial", "AppSec", "Secure SDLC", "Secure development lifecycle.", "Documented in guide Section 12; process not audited");
add("SEC", 7, "Built", "AppSec", "No hard-coded credentials", "No hardcoded credentials in code.", "CI gitleaks history scan");
add("SEC", 8, "Built", "AppSec", "Input validation", "Boundary validation on every command.", "Service-level validation; ZAP baseline");
add("SEC", 9, "Partial", "AppSec", "Vulnerability remediation", "Remediation process.", "Trivy/dependency audits in CI; formal process documented only");
add("SEC", 10, "Built", "AppSec", "Security testing", "Automated security testing in CI.", "ci.yml security job (gitleaks, Trivy, SBOM, ZAP)");
add("SEC", 11, "Built", "Data", "Encryption in transit", "TLS at the edge.", "deploy/nginx/nginx.conf; Phase6HardeningTests");
add("SEC", 12, "Out", "Data", "Encryption at rest", "At-rest encryption.", "Host volume encryption documented; not implemented in-app");
add("SEC", 13, "Partial", "Data", "Data sovereignty", "On-premise data sovereignty.", "On-prem deployment; formal sovereignty evidence organisational");
add("SEC", 14, "Out", "Data", "Digital signatures", "Digital signatures.", "Out of scope (Desirable)");
add("SEC", 15, "Built", "Audit", "Comprehensive logs", "Structured JSON logs with correlation IDs.", "Serilog JSON; CorrelationIdMiddleware");
add("SEC", 16, "Built", "Audit", "Tamper resistance", "Hash-chained append-only audit.", "integration: AuditTests; e2e: audit.spec.ts");
add("SEC", 17, "Partial", "Audit", "SIEM integration", "SIEM forwarding.", "Vector forwards JSON; SIEM target not configured in demo");
add("SEC", 18, "Built", "Infra", "Network segmentation", "Internal-only compose network.", "deploy/docker-compose.yml");
add("SEC", 19, "Out", "Infra", "Endpoint agents", "EDR/FIM endpoint agents.", "Out of scope: organisational control");
add("SEC", 20, "Out", "Infra", "Host hardening", "CIS host hardening.", "Documented in runbook; not evidenced on real hosts");
add("SEC", 21, "Out", "Infra", "Patch management", "Host patch management.", "Out of scope: organisational control");
add("SEC", 23, "Built", "API", "API authentication", "JWT RS256 and scoped device keys.", "integration: Iam tests; Phase4TraceQualityTests");
add("SEC", 25, "Out", "Compliance", "Policy compliance", "Compliance certification.", "Out of scope: no formal certification claimed");
add("SEC", 41, "Built", "Audit", "Tamper resistance (triggers)", "Append-only triggers and verify endpoint.", "integration: AuditTests");
add("SEC", 51, "Built", "Identity", "IAM module", "IAM administration screens.", "integration: IamAdminTests; e2e: auth.spec.ts");
add("SEC", 52, "Built", "Identity", "Role administration", "Role and permission management.", "integration: IamAdminTests");
add("SEC", 53, "Built", "Identity", "Time-bound access", "Time-bound access grants.", "integration: Iam tests");
add("SEC", 61, "Built", "Credentials", "Password policy", "Configurable password policy.", "tests/Unit PasswordPolicyTests");
add("SEC", 62, "Built", "Credentials", "No plain-text credentials", "Argon2id password hashing.", "tests/Unit Argon2idPasswordHasherTests");
add("SEC", 63, "Built", "Credentials", "Session timeout and concurrency", "Idle/absolute timeouts and session cap.", "integration: IamAuthTests");
add("SEC", 64, "Built", "Credentials", "Backend termination", "Server-side session revocation.", "integration: IamAuthTests; Sessions screen");
add("SEC", 65, "Built", "Credentials", "Generic login errors", "Uniform login errors without enumeration.", "integration: IamAuthTests; e2e: auth.spec.ts");
add("SEC", 66, "Built", "Assurance", "OWASP mapping", "OWASP Top 10 control mapping.", "docs/threat-model.md");
add("SEC", 67, "Out", "Assurance", "VA/PT remediation", "Vulnerability assessment and penetration test.", "Acceptance-stage deliverable; not claimed");
add("SEC", 68, "Built", "Assurance", "Strong encryption", "Argon2id, RS256, SHA-256, AES-256-GCM.", "src/Modules/Iam/Security; tests");
add("SEC", 69, "Built", "Assurance", "OSS disclosure", "Third-party licence inventory.", "docs/oss-inventory.md");
add("SEC", 70, "Built", "Assurance", "Architecture documentation", "ADRs and diagrams.", "docs/adr/; README architecture diagram");
add("SEC", 71, "Out", "Monitoring", "FIM integration", "File integrity monitoring.", "Out of scope: host control");
add("SEC", 72, "Out", "Monitoring", "CIS baseline", "CIS Level 1 hardening evidence.", "Out of scope: host control");
add("SEC", 73, "Partial", "Monitoring", "Security event forwarding", "SIEM event forwarding.", "Vector pipeline built; SIEM target not configured");
add("SEC", 74, "Partial", "Monitoring", "Event field completeness", "Complete event fields.", "Structured logs carry correlation IDs; SIEM schema partial");
add("SEC", 75, "Out", "Monitoring", "Database event logging", "pgAudit database logging.", "pgAudit extension not installed; app-level audit schema covers application events");
add("SEC", 76, "Partial", "Lifecycle", "Confidentiality and integrity", "End-to-end confidentiality and integrity.", "TLS + hash chain built; end-to-end guarantees partial");
add("SEC", 77, "Out", "Lifecycle", "Patch support", "Security patch support.", "Out of scope: commercial commitment");
add("SEC", 78, "Partial", "Lifecycle", "Security acceptance testing", "Security testing in acceptance.", "CI gates built; formal acceptance run partial");
add("SEC", 79, "Built", "Lifecycle", "User lifecycle controls", "Disable revokes sessions.", "integration: Phase6HardeningTests");
add("SEC", 80, "Partial", "Lifecycle", "Log retention", "Log retention and integrity.", "Policy documented; purge/partitioning not built");

// ---------- Quality ----------
add("QM", 1, "Built", "Quality", "Quality master data", "Defect codes with severity.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("QM", 2, "Built", "Quality", "Check parameters", "Inspection checkpoints.", "integration: Phase4TraceQualityTests");
add("QM", 3, "Built", "Quality", "Reference standards", "Inspection templates.", "integration: Phase4TraceQualityTests");
add("QM", 4, "Built", "Quality", "Defect-code master", "Defect code catalogue.", "integration: Phase4TraceQualityTests");
add("QM", 5, "Built", "Quality", "Sampling-plan master", "Sampling plans with lot-size lookup.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("QM", 6, "Built", "Quality", "Disposition master", "Disposition statuses accept/rework/block/reject.", "integration: Phase4TraceQualityTests");
add("QM", 7, "Partial", "Quality", "Roles & responsibilities", "Quality roles in permission catalogue.", "Quality permissions exist; role matrix partial");
add("QM", 8, "Out", "Quality", "Document control", "Controlled SOP/document versioning.", "Out of scope: controlled SOP/document versioning");
add("QM", 9, "Built", "Quality", "Real-time inspection entry", "Live inspection form with measured values.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
for (const id of range(10, 31)) { add("QM", id, "Out", "Quality", "Per-process inspection suite", "Process-specific inspection form.", "Out of scope: 22 process-specific forms outside the vertical slice"); }
add("QM", 32, "Built", "Quality", "Quality gate", "QC gate blocks WIP movement.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("QM", 33, "Built", "Quality", "Usage decision", "Disposition usage decisions.", "integration: Phase4TraceQualityTests");
add("QM", 34, "Built", "Quality", "NCM", "Non-conformance management.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("QM", 35, "Built", "Quality", "CAPA", "CAPA actions with evidence-backed closure.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("QM", 36, "Partial", "Quality", "Rework", "Rework management.", "Disposition rework exists; full rework loop partial");
add("QM", 37, "Partial", "Quality", "Replacement management", "Replacement management.", "Trace units support returns; full replacement loop partial");
add("QM", 38, "Built", "Quality", "Scrap & decommission QC", "QC confirmation before decommission.", "integration: Phase4TraceQualityTests; e2e: phase4.spec.ts");
add("QM", 39, "Partial", "Quality", "Complaint traceability", "Complaint traceability to serialised equipment.", "Complaints link to batches; serialised linkage partial");
add("QM", 40, "Out", "Quality", "Machine data capture", "Machine data capture for QC.", "Requires equipment instrumentation; out of scope");
add("QM", 41, "Out", "Quality", "Inspection device integration", "Inspection device integration.", "Requires vendor test equipment; out of scope");
add("QM", 42, "Partial", "Quality", "T&T quality linkage", "Track & Trace quality linkage.", "QC gate linkage built; full linkage partial");
for (const id of range(43, 78)) { add("QM", id, "Out", "Quality", "Controls, reporting & adoption", "Beyond-core quality requirement.", "Out of scope: discipline-specific or organisational quality requirement"); }

// ---------- Generate + validate ----------
const rows = Object.keys(M).sort();
if (rows.length !== 361) {
  throw new Error(`Expected 361 requirement rows, mapped ${rows.length}`);
}

const csvEscape = (value) => (typeof value !== "string" ? value : `"${value.replace(/"/g, '""')}"`);

const baselineHeader = ["req_id", "family", "area", "sub_category", "statement", "priority"];
const baselineLines = [baselineHeader.join(",")];
for (const id of rows) {
  const row = M[id];
  let priority = MANDATORY;
  if (id === "ERP-F-010") priority = TBD;
  if (id === "TECH-063" || id === "TECH-077") priority = IMPORTANT;
  if (id === "SEC-014" || id === "TT-F-043") priority = DESIRABLE;
  baselineLines.push([id, id.split("-")[0], csvEscape(row.area), csvEscape(row.sub), csvEscape(row.statement), priority].join(","));
}
fs.writeFileSync(baselinePath, baselineLines.join("\n") + "\n");

const matrixHeader = ["req_id", "family", "area", "sub_category", "priority", "status", "module", "screen_or_endpoint", "evidence", "notes"];
const matrixLines = [matrixHeader.join(",")];
const familyCounts = {};
for (const id of rows) {
  const row = M[id];
  const family = id.split("-")[0];
  familyCounts[family] = familyCounts[family] || { Built: 0, Partial: 0, Out: 0 };
  familyCounts[family][row.status] += 1;
  const priority = id === "ERP-F-010" ? TBD : id === "TECH-063" || id === "TECH-077" ? IMPORTANT : id === "SEC-014" || id === "TT-F-043" ? DESIRABLE : MANDATORY;
  const module = { ERP: "Modules", TT: "Trace", TECH: "Platform", SEC: "IAM", QM: "Quality" }[family];
  const screen = row.status === "Built" ? "see evidence" : "-";
  const evidence = row.status === "Built" ? (row.evidence || "integration tests") : "-";
  const notes = row.status === "Built" ? "" : row.evidence;
  matrixLines.push([id, family, csvEscape(row.area), csvEscape(row.sub), priority, row.status, module, screen, csvEscape(evidence), csvEscape(notes)].join(","));
}
fs.writeFileSync(matrixPath, matrixLines.join("\n") + "\n");

// Assert against the guide's published totals.
let failed = false;
for (const [family, spec] of Object.entries(FAMILIES)) {
  const counts = familyCounts[family];
  const ok = counts.Built === spec.built && counts.Partial === spec.partial && counts.Out === spec.out;
  console.log(`${family}: Built ${counts.Built}/${spec.built}, Partial ${counts.Partial}/${spec.partial}, Out ${counts.Out}/${spec.out} ${ok ? "OK" : "MISMATCH"}`);
  failed = failed || !ok;
}
if (failed) {
  throw new Error("Family totals do not match the guide's published numbers (146/88/127).");
}
console.log(`Generated ${rows.length} baseline rows and ${rows.length} matrix rows.`);
