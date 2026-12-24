import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { Badge, Button, ErrorText, LoadingText, PageHeader, StatCard, SuccessText } from "../components/ui";
import { api, errorMessage, unwrap, type ExecutiveDashboardResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { money, num, percent } from "../lib/ops";

export function ExecutiveDashboardPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("reporting.read")) {
    return <NoAccess permission="reporting.read" />;
  }
  return <ExecutiveContent />;
}

function DrillLink({ to, label }: { to: string; label: string }) {
  return (
    <Link to={to} className="inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2">
      {label}
      <span aria-hidden="true">→</span>
    </Link>
  );
}

function ExecutiveContent() {
  const { hasPermission } = useAuth();
  const canRefresh = hasPermission("reporting.refresh");
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const dashboard = useQuery({
    queryKey: ["reporting", "executive"],
    queryFn: () => unwrap<ExecutiveDashboardResponse>(api.GET("/api/v1/reporting/executive")),
    refetchInterval: 30_000,
  });

  async function refresh() {
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const refreshed = await unwrap<ExecutiveDashboardResponse>(api.POST("/api/v1/reporting/refresh"));
      setSuccess(`Executive snapshot refreshed at ${formatDateTime(refreshed.generatedAt)}.`);
      void queryClient.invalidateQueries({ queryKey: ["reporting"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  const data = dashboard.data;
  const metrics = data?.metrics;

  return (
    <div className="space-y-5">
      <PageHeader
        title="Executive Dashboard"
        subtitle="Cross-module snapshot refreshed by the background worker every five minutes, or on demand"
        actions={
          canRefresh ? (
            <Button onClick={() => void refresh()} disabled={busy}>
              {busy ? "Refreshing…" : "Refresh metrics"}
            </Button>
          ) : undefined
        }
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="flex flex-wrap items-center gap-2">
        {data && <Badge tone="good">Snapshot {formatDateTime(data.generatedAt)}</Badge>}
        <Badge>Worker cadence 5 min</Badge>
        <Link to="/reports/operations" className="text-xs font-semibold text-teal hover:text-teal-2">
          Open operational reports →
        </Link>
      </div>

      {dashboard.isLoading && <LoadingText />}
      {dashboard.isError && <ErrorText message={errorMessage(dashboard.error)} />}

      {metrics && (
        <>
          <section className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 className="text-[15px] font-semibold text-ink">Order-to-Cash</h2>
              <div className="flex flex-wrap gap-3">
                <DrillLink to="/sales/orders" label="Sales orders" />
                <DrillLink to="/sales/collections" label="Collections & AR" />
                <DrillLink to="/sales/fulfilment" label="Deliveries & invoices" />
              </div>
            </div>
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <StatCard label="Revenue YTD" value={money(metrics.revenueYtd)} hint="Posted sales invoice subtotal" hintTone="good" />
              <StatCard
                label="Receivable outstanding"
                value={money(metrics.receivableOutstanding)}
                hint="Open customer invoices"
                hintTone={num(metrics.receivableOutstanding) > 0 ? "warn" : "good"}
              />
              <StatCard label="Open sales orders" value={String(num(metrics.openSalesOrders))} hint="Confirmed, partially fulfilled or fulfilled" />
              <StatCard
                label="Credit-held orders"
                value={String(num(metrics.creditHeldOrders))}
                hint={num(metrics.creditHeldOrders) > 0 ? "Awaiting finance release" : "No orders blocked"}
                hintTone={num(metrics.creditHeldOrders) > 0 ? "bad" : "good"}
              />
            </div>
          </section>

          <section className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 className="text-[15px] font-semibold text-ink">Procurement & Inventory</h2>
              <div className="flex flex-wrap gap-3">
                <DrillLink to="/procurement/purchase-orders" label="Purchase orders" />
                <DrillLink to="/procurement/three-way-match" label="Three-way match" />
                <DrillLink to="/inventory/stock" label="Stock on-hand" />
              </div>
            </div>
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <StatCard label="Procurement spend" value={money(metrics.procurementSpend)} hint="Committed purchase order value" />
              <StatCard label="Open purchase orders" value={String(num(metrics.openPurchaseOrders))} hint="Not yet fully received / closed" />
              <StatCard
                label="Pending match exceptions"
                value={String(num(metrics.pendingThreeWayExceptions))}
                hint="Invoices held or unmatched"
                hintTone={num(metrics.pendingThreeWayExceptions) > 0 ? "warn" : "good"}
              />
              <StatCard label="Inventory value" value={money(metrics.inventoryValue)} hint="Stock ledger valuation" />
              <StatCard
                label="Low stock items"
                value={String(num(metrics.lowStockItems))}
                hint="On-hand below minimum"
                hintTone={num(metrics.lowStockItems) > 0 ? "warn" : "good"}
              />
              <StatCard
                label="Expiring soon batches"
                value={String(num(metrics.expiringSoonBatches))}
                hint="Within 30 days"
                hintTone={num(metrics.expiringSoonBatches) > 0 ? "warn" : "good"}
              />
            </div>
          </section>

          <section className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 className="text-[15px] font-semibold text-ink">Production & Maintenance</h2>
              <div className="flex flex-wrap gap-3">
                <DrillLink to="/production/orders" label="Production orders" />
                <DrillLink to="/maintenance" label="Maintenance board" />
              </div>
            </div>
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <StatCard
                label="Average production yield"
                value={percent(metrics.averageProductionYieldPercent)}
                hint="Good output / total output"
                hintTone={num(metrics.averageProductionYieldPercent) >= 95 ? "good" : "warn"}
              />
              <StatCard label="Open production orders" value={String(num(metrics.openProductionOrders))} hint="Planned, released or in progress" />
              <StatCard
                label="Machine availability"
                value={percent(metrics.averageMachineAvailabilityPercent)}
                hint="Average across monitored assets"
                hintTone={num(metrics.averageMachineAvailabilityPercent) >= 90 ? "good" : "warn"}
              />
              <StatCard label="Open maintenance work orders" value={String(num(metrics.openMaintenanceWorkOrders))} hint="Open or in progress" />
            </div>
          </section>

          <section className="space-y-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 className="text-[15px] font-semibold text-ink">Quality & Traceability</h2>
              <div className="flex flex-wrap gap-3">
                <DrillLink to="/quality/ncm" label="NCM / CAPA" />
                <DrillLink to="/trace" label="Trace control tower" />
              </div>
            </div>
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <StatCard
                label="Quality pass rate"
                value={percent(metrics.qualityPassRatePercent)}
                hint="Accepted dispositions / inspections"
                hintTone={num(metrics.qualityPassRatePercent) >= 90 ? "good" : "warn"}
              />
              <StatCard
                label="Open NCMs"
                value={String(num(metrics.openNcms))}
                hint="Non-conformances not yet closed"
                hintTone={num(metrics.openNcms) > 0 ? "bad" : "good"}
              />
              <StatCard label="CAPA closure rate" value={percent(metrics.capaClosureRatePercent)} hint="Closed / total CAPA actions" />
              <StatCard label="Trace units" value={String(num(metrics.traceTotalUnits))} hint={`${num(metrics.traceWipUnits)} work in progress`} />
              <StatCard
                label="Open trace exceptions"
                value={String(num(metrics.openTraceExceptions))}
                hint="Duplicate / routing exceptions"
                hintTone={num(metrics.openTraceExceptions) > 0 ? "bad" : "good"}
              />
              <StatCard label="Scans today" value={String(num(metrics.scansToday))} hint="Across all scan points" />
              <StatCard
                label="Duplicate rejections today"
                value={String(num(metrics.duplicateRejectionsToday))}
                hint="Serial re-scan blocks"
                hintTone={num(metrics.duplicateRejectionsToday) > 0 ? "warn" : "good"}
              />
            </div>
          </section>
        </>
      )}
    </div>
  );
}
