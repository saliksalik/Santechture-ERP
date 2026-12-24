import { lazy, Suspense, type ReactNode } from "react";
import { createBrowserRouter } from "react-router";

import { LoginPage } from "../pages/LoginPage";
import { AppShell } from "./AppShell";
import { RequireAuth } from "./RequireAuth";

const HomePage = lazy(() => import("../pages/HomePage").then((module) => ({ default: module.HomePage })));
const ApprovalsPage = lazy(() => import("../pages/ApprovalsPage").then((module) => ({ default: module.ApprovalsPage })));
const WorkflowPage = lazy(() => import("../pages/WorkflowPage").then((module) => ({ default: module.WorkflowPage })));
const UsersPage = lazy(() => import("../pages/UsersPage").then((module) => ({ default: module.UsersPage })));
const RolesPage = lazy(() => import("../pages/RolesPage").then((module) => ({ default: module.RolesPage })));
const SessionsPage = lazy(() => import("../pages/SessionsPage").then((module) => ({ default: module.SessionsPage })));
const AuditPage = lazy(() => import("../pages/AuditPage").then((module) => ({ default: module.AuditPage })));

const ProcurementVendorsPage = lazy(() => import("../pages/ProcurementVendorsPage").then((module) => ({ default: module.ProcurementVendorsPage })));
const ProcurementRequisitionsPage = lazy(() =>
  import("../pages/ProcurementRequisitionsPage").then((module) => ({ default: module.ProcurementRequisitionsPage })),
);
const ProcurementPurchaseOrdersPage = lazy(() =>
  import("../pages/ProcurementPurchaseOrdersPage").then((module) => ({ default: module.ProcurementPurchaseOrdersPage })),
);
const ProcurementGoodsReceiptsPage = lazy(() =>
  import("../pages/ProcurementGoodsReceiptsPage").then((module) => ({ default: module.ProcurementGoodsReceiptsPage })),
);
const ProcurementThreeWayMatchPage = lazy(() =>
  import("../pages/ProcurementThreeWayMatchPage").then((module) => ({ default: module.ProcurementThreeWayMatchPage })),
);
const ProcurementPaymentProposalsPage = lazy(() =>
  import("../pages/ProcurementPaymentProposalsPage").then((module) => ({ default: module.ProcurementPaymentProposalsPage })),
);

const InventoryStockPage = lazy(() => import("../pages/InventoryStockPage").then((module) => ({ default: module.InventoryStockPage })));
const InventoryLedgerPage = lazy(() => import("../pages/InventoryLedgerPage").then((module) => ({ default: module.InventoryLedgerPage })));
const InventoryTransfersPage = lazy(() => import("../pages/InventoryTransfersPage").then((module) => ({ default: module.InventoryTransfersPage })));
const InventoryCountsPage = lazy(() => import("../pages/InventoryCountsPage").then((module) => ({ default: module.InventoryCountsPage })));
const InventoryMastersPage = lazy(() => import("../pages/InventoryMastersPage").then((module) => ({ default: module.InventoryMastersPage })));

const FinancePage = lazy(() => import("../pages/FinancePage").then((module) => ({ default: module.FinancePage })));
const FinanceJournalsPage = lazy(() => import("../pages/FinanceJournalsPage").then((module) => ({ default: module.FinanceJournalsPage })));
const FinanceBudgetsPage = lazy(() => import("../pages/FinanceBudgetsPage").then((module) => ({ default: module.FinanceBudgetsPage })));
const FinanceMastersPage = lazy(() => import("../pages/FinanceMastersPage").then((module) => ({ default: module.FinanceMastersPage })));

const ProductionOrdersPage = lazy(() => import("../pages/ProductionOrdersPage").then((module) => ({ default: module.ProductionOrdersPage })));
const ProductionBomsPage = lazy(() => import("../pages/ProductionBomsPage").then((module) => ({ default: module.ProductionBomsPage })));
const ProductionMrpPage = lazy(() => import("../pages/ProductionMrpPage").then((module) => ({ default: module.ProductionMrpPage })));
const ProductionCostingPage = lazy(() => import("../pages/ProductionCostingPage").then((module) => ({ default: module.ProductionCostingPage })));
const MaintenanceBoardPage = lazy(() => import("../pages/MaintenanceBoardPage").then((module) => ({ default: module.MaintenanceBoardPage })));
const MaintenanceAssetsPage = lazy(() => import("../pages/MaintenanceAssetsPage").then((module) => ({ default: module.MaintenanceAssetsPage })));
const MachineHealthPage = lazy(() => import("../pages/MachineHealthPage").then((module) => ({ default: module.MachineHealthPage })));
const TraceControlTowerPage = lazy(() => import("../pages/TraceControlTowerPage").then((module) => ({ default: module.TraceControlTowerPage })));
const TraceExplorerPage = lazy(() => import("../pages/TraceExplorerPage").then((module) => ({ default: module.TraceExplorerPage })));
const TraceScanConsolePage = lazy(() => import("../pages/TraceScanConsolePage").then((module) => ({ default: module.TraceScanConsolePage })));
const TracePackingPage = lazy(() => import("../pages/TracePackingPage").then((module) => ({ default: module.TracePackingPage })));
const TraceDecommissionPage = lazy(() => import("../pages/TraceDecommissionPage").then((module) => ({ default: module.TraceDecommissionPage })));
const QualityInspectionsPage = lazy(() => import("../pages/QualityInspectionsPage").then((module) => ({ default: module.QualityInspectionsPage })));
const QualityNcmPage = lazy(() => import("../pages/QualityNcmPage").then((module) => ({ default: module.QualityNcmPage })));
const QualityAnalyticsPage = lazy(() => import("../pages/QualityAnalyticsPage").then((module) => ({ default: module.QualityAnalyticsPage })));
const SalesCustomersPage = lazy(() => import("../pages/SalesCustomersPage").then((module) => ({ default: module.SalesCustomersPage })));
const SalesOrdersPage = lazy(() => import("../pages/SalesOrdersPage").then((module) => ({ default: module.SalesOrdersPage })));
const SalesFulfilmentPage = lazy(() => import("../pages/SalesFulfilmentPage").then((module) => ({ default: module.SalesFulfilmentPage })));
const SalesCollectionsPage = lazy(() => import("../pages/SalesCollectionsPage").then((module) => ({ default: module.SalesCollectionsPage })));
const FixedAssetsPage = lazy(() => import("../pages/FixedAssetsPage").then((module) => ({ default: module.FixedAssetsPage })));
const ExecutiveDashboardPage = lazy(() => import("../pages/ExecutiveDashboardPage").then((module) => ({ default: module.ExecutiveDashboardPage })));
const ReportsPage = lazy(() => import("../pages/ReportsPage").then((module) => ({ default: module.ReportsPage })));

function PageFallback() {
  return <div className="flex min-h-[40vh] items-center justify-center text-sm text-muted">Loading…</div>;
}

function page(element: ReactNode) {
  return <Suspense fallback={<PageFallback />}>{element}</Suspense>;
}

export const router = createBrowserRouter([
  { path: "/login", element: <LoginPage /> },
  {
    path: "/",
    element: <RequireAuth />,
    children: [
      {
        element: <AppShell />,
        children: [
          { index: true, element: page(<HomePage />) },
          { path: "approvals", element: page(<ApprovalsPage />) },
          { path: "workflow", element: page(<WorkflowPage />) },
          { path: "admin/users", element: page(<UsersPage />) },
          { path: "admin/roles", element: page(<RolesPage />) },
          { path: "admin/sessions", element: page(<SessionsPage />) },
          { path: "audit", element: page(<AuditPage />) },
          { path: "procurement/vendors", element: page(<ProcurementVendorsPage />) },
          { path: "procurement/requisitions", element: page(<ProcurementRequisitionsPage />) },
          { path: "procurement/purchase-orders", element: page(<ProcurementPurchaseOrdersPage />) },
          { path: "procurement/goods-receipts", element: page(<ProcurementGoodsReceiptsPage />) },
          { path: "procurement/three-way-match", element: page(<ProcurementThreeWayMatchPage />) },
          { path: "procurement/payment-proposals", element: page(<ProcurementPaymentProposalsPage />) },
          { path: "inventory/stock", element: page(<InventoryStockPage />) },
          { path: "inventory/ledger", element: page(<InventoryLedgerPage />) },
          { path: "inventory/transfers", element: page(<InventoryTransfersPage />) },
          { path: "inventory/counts", element: page(<InventoryCountsPage />) },
          { path: "inventory/masters", element: page(<InventoryMastersPage />) },
          { path: "finance", element: page(<FinancePage />) },
          { path: "finance/journals", element: page(<FinanceJournalsPage />) },
          { path: "finance/budgets", element: page(<FinanceBudgetsPage />) },
          { path: "finance/fixed-assets", element: page(<FixedAssetsPage />) },
          { path: "finance/masters", element: page(<FinanceMastersPage />) },
          { path: "production/orders", element: page(<ProductionOrdersPage />) },
          { path: "production/boms", element: page(<ProductionBomsPage />) },
          { path: "production/mrp", element: page(<ProductionMrpPage />) },
          { path: "production/costing", element: page(<ProductionCostingPage />) },
          { path: "maintenance", element: page(<MaintenanceBoardPage />) },
          { path: "maintenance/assets", element: page(<MaintenanceAssetsPage />) },
          { path: "maintenance/health", element: page(<MachineHealthPage />) },
          { path: "trace", element: page(<TraceControlTowerPage />) },
          { path: "trace/explorer", element: page(<TraceExplorerPage />) },
          { path: "trace/scans", element: page(<TraceScanConsolePage />) },
          { path: "trace/packing", element: page(<TracePackingPage />) },
          { path: "trace/decommission", element: page(<TraceDecommissionPage />) },
          { path: "quality/inspections", element: page(<QualityInspectionsPage />) },
          { path: "quality/ncm", element: page(<QualityNcmPage />) },
          { path: "quality/analytics", element: page(<QualityAnalyticsPage />) },
          { path: "sales/customers", element: page(<SalesCustomersPage />) },
          { path: "sales/quotations", element: page(<SalesOrdersPage />) },
          { path: "sales/fulfilment", element: page(<SalesFulfilmentPage />) },
          { path: "sales/collections", element: page(<SalesCollectionsPage />) },
          { path: "reports", element: page(<ExecutiveDashboardPage />) },
          { path: "reports/operations", element: page(<ReportsPage />) },
        ],
      },
    ],
  },
]);
