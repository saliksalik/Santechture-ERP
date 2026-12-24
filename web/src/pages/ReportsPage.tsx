import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Card, ErrorText, LoadingText, PageHeader, StatCard } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type ArAgeingResponse,
  type ControlTowerResponse,
  type InventoryReportResponse,
  type ProcurementReportResponse,
  type ProductionReportResponse,
  type QualityAnalyticsResponse,
  type ReliabilityResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { dateOnly, humanize, money, num, percent, qty, statusTone } from "../lib/ops";

const tabs = [
  { id: "procurement", label: "Procurement" },
  { id: "inventory", label: "Inventory" },
  { id: "production", label: "Production" },
  { id: "maintenance", label: "Maintenance" },
  { id: "quality", label: "Quality" },
  { id: "trace", label: "Trace" },
  { id: "ar", label: "AR Ageing" },
] as const;

type TabId = (typeof tabs)[number]["id"];

export function ReportsPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("reporting.read")) {
    return <NoAccess permission="reporting.read" />;
  }
  return <ReportsContent />;
}

function ReportsContent() {
  const [tab, setTab] = useState<TabId>("procurement");

  return (
    <div className="space-y-5">
      <PageHeader
        title="Operational Reports"
        subtitle="Spend, inventory health, production yield, maintenance reliability, quality Pareto, trace throughput and AR ageing"
        actions={
          <Link to="/reports" className="text-xs font-semibold text-teal hover:text-teal-2">
            ← Executive dashboard
          </Link>
        }
      />
      <div className="flex flex-wrap gap-1.5" role="tablist" aria-label="Report sections">
        {tabs.map((item) => (
          <button
            key={item.id}
            type="button"
            role="tab"
            aria-selected={tab === item.id}
            onClick={() => setTab(item.id)}
            className={`rounded-md px-3 py-1.5 text-xs font-semibold transition ${
              tab === item.id ? "bg-teal text-white" : "border border-line bg-card text-ink-2 hover:border-teal/40 hover:text-teal"
            }`}
          >
            {item.label}
          </button>
        ))}
      </div>
      {tab === "procurement" && <ProcurementReport />}
      {tab === "inventory" && <InventoryReport />}
      {tab === "production" && <ProductionReport />}
      {tab === "maintenance" && <MaintenanceReport />}
      {tab === "quality" && <QualityReport />}
      {tab === "trace" && <TraceReport />}
      {tab === "ar" && <ArAgeingReport />}
    </div>
  );
}

function ProcurementReport() {
  const query = useQuery({
    queryKey: ["reporting", "procurement"],
    queryFn: () => unwrap<ProcurementReportResponse>(api.GET("/api/v1/reporting/procurement")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-2">
        <Badge>Generated {formatDateTime(data.generatedAt)}</Badge>
        <Link to="/procurement/purchase-orders" className="text-xs font-semibold text-teal hover:text-teal-2">
          Purchase orders →
        </Link>
      </div>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Total spend" value={money(data.totalSpend)} hint="Committed PO value (submitted onwards)" />
        <StatCard label="Purchase orders" value={String(num(data.purchaseOrderCount))} hint="Active and closed orders" />
        <StatCard label="Avg PR → PO days" value={data.averagePrToPoDays == null ? "—" : `${num(data.averagePrToPoDays)} d`} hint="Request to order cycle" />
        <StatCard label="Median PR → PO days" value={data.medianPrToPoDays == null ? "—" : `${num(data.medianPrToPoDays)} d`} hint="Typical cycle time" />
      </div>
      <div className="grid gap-5 xl:grid-cols-2">
        <Card>
          <h2 className="mb-3 text-[15px] font-semibold text-ink">Spend by category</h2>
          <Table>
            <THead>
              <Th>Category</Th>
              <Th className="text-right">Spend</Th>
            </THead>
            <TBody>
              {data.spendByCategory.length === 0 && <EmptyRow colSpan={2} message="No committed spend yet." />}
              {data.spendByCategory.map((row) => (
                <Tr key={row.category}>
                  <Td className="text-xs">{humanize(row.category)}</Td>
                  <Td className="text-right text-xs font-semibold">{money(row.amount)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        </Card>
        <Card>
          <h2 className="mb-3 text-[15px] font-semibold text-ink">Top vendors by spend</h2>
          <Table>
            <THead>
              <Th>Vendor</Th>
              <Th className="text-right">POs</Th>
              <Th className="text-right">Spend</Th>
            </THead>
            <TBody>
              {data.topVendors.length === 0 && <EmptyRow colSpan={3} message="No vendor spend yet." />}
              {data.topVendors.map((row) => (
                <Tr key={row.vendorId}>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{row.vendorCode}</span> · {row.vendorName}
                  </Td>
                  <Td className="text-right text-xs">{num(row.purchaseOrderCount)}</Td>
                  <Td className="text-right text-xs font-semibold">{money(row.totalSpend)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        </Card>
        <Card>
          <h2 className="mb-3 text-[15px] font-semibold text-ink">Three-way match exceptions</h2>
          <Table>
            <THead>
              <Th>Reason</Th>
              <Th className="text-right">Count</Th>
              <Th className="text-right">Amount</Th>
            </THead>
            <TBody>
              {data.matchExceptions.length === 0 && <EmptyRow colSpan={3} message="No pending match exceptions." />}
              {data.matchExceptions.map((row) => (
                <Tr key={row.reason}>
                  <Td className="text-xs">{humanize(row.reason)}</Td>
                  <Td className="text-right text-xs">{num(row.count)}</Td>
                  <Td className="text-right text-xs">{money(row.amount)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        </Card>
        <Card>
          <h2 className="mb-3 text-[15px] font-semibold text-ink">Purchase orders</h2>
          <Table>
            <THead>
              <Th>PO</Th>
              <Th>Vendor</Th>
              <Th>Status</Th>
              <Th className="text-right">Total</Th>
            </THead>
            <TBody>
              {data.purchaseOrders.length === 0 && <EmptyRow colSpan={4} message="No purchase orders." />}
              {data.purchaseOrders.map((row) => (
                <Tr key={row.poNo}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{row.poNo}</Td>
                  <Td className="text-xs">{row.vendorName}</Td>
                  <Td>
                    <Badge tone={statusTone(row.status)}>{humanize(row.status)}</Badge>
                  </Td>
                  <Td className="text-right text-xs font-semibold">{money(row.totalAmount)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        </Card>
      </div>
    </div>
  );
}

function InventoryReport() {
  const query = useQuery({
    queryKey: ["reporting", "inventory"],
    queryFn: () => unwrap<InventoryReportResponse>(api.GET("/api/v1/reporting/inventory")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-2">
        <Badge>Generated {formatDateTime(data.generatedAt)}</Badge>
        <Link to="/inventory/stock" className="text-xs font-semibold text-teal hover:text-teal-2">
          Stock on-hand →
        </Link>
      </div>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <StatCard label="Inventory value" value={money(data.totalValue)} hint="Ledger valuation" />
        <StatCard label="SKUs in stock" value={String(num(data.skuCount))} hint="Items with positive on-hand" />
        <StatCard label="Low stock items" value={String(num(data.lowStockCount))} hint="Below minimum" hintTone={num(data.lowStockCount) > 0 ? "warn" : "good"} />
        <StatCard label="Expiring soon" value={String(num(data.expiringSoonBatches))} hint="Batches within 30 days" hintTone={num(data.expiringSoonBatches) > 0 ? "warn" : "good"} />
        <StatCard label="Expired batches" value={String(num(data.expiredBatches))} hint="Past expiry with stock" hintTone={num(data.expiredBatches) > 0 ? "bad" : "good"} />
      </div>
      <Card>
        <h2 className="mb-3 text-[15px] font-semibold text-ink">Inventory health by item</h2>
        <Table>
          <THead>
            <Th>Item</Th>
            <Th>Category</Th>
            <Th className="text-right">On hand</Th>
            <Th className="text-right">Min stock</Th>
            <Th className="text-right">Value</Th>
            <Th>Health</Th>
          </THead>
          <TBody>
            {data.items.length === 0 && <EmptyRow colSpan={6} message="No items defined." />}
            {data.items.map((row) => (
              <Tr key={row.itemId}>
                <Td className="text-xs">
                  <span className="font-mono text-[11px] font-semibold text-ink">{row.itemCode}</span> · {row.itemName}
                </Td>
                <Td className="text-xs">{humanize(row.category)}</Td>
                <Td className="text-right text-xs">{qty(row.onHand)}</Td>
                <Td className="text-right text-xs">{qty(row.minStock)}</Td>
                <Td className="text-right text-xs font-semibold">{money(row.value)}</Td>
                <Td>
                  <Badge tone={row.lowStock ? "warn" : num(row.onHand) > 0 ? "good" : "neutral"}>
                    {row.lowStock ? "Low stock" : num(row.onHand) > 0 ? "Healthy" : "No stock"}
                  </Badge>
                </Td>
              </Tr>
            ))}
          </TBody>
        </Table>
      </Card>
      <Card>
        <h2 className="mb-3 text-[15px] font-semibold text-ink">Expiring & expired batches</h2>
        <Table>
          <THead>
            <Th>Item</Th>
            <Th>Batch</Th>
            <Th>Expiry</Th>
            <Th className="text-right">Quantity</Th>
          </THead>
          <TBody>
            {data.expiringBatches.length === 0 && <EmptyRow colSpan={4} message="No batches expiring within 30 days or expired." />}
            {data.expiringBatches.map((row) => (
              <Tr key={`${row.itemId}-${row.batchNo}`}>
                <Td className="text-xs">
                  <span className="font-mono text-[11px] font-semibold text-ink">{row.itemCode}</span> · {row.itemName}
                </Td>
                <Td className="font-mono text-[11px]">{row.batchNo}</Td>
                <Td className="whitespace-nowrap text-xs">{dateOnly(row.expiryDate)}</Td>
                <Td className="text-right text-xs">{qty(row.quantity)}</Td>
              </Tr>
            ))}
          </TBody>
        </Table>
      </Card>
    </div>
  );
}

function ProductionReport() {
  const query = useQuery({
    queryKey: ["reporting", "production"],
    queryFn: () => unwrap<ProductionReportResponse>(api.GET("/api/v1/reporting/production")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-2">
        <Badge>Generated {formatDateTime(data.generatedAt)}</Badge>
        <Link to="/production/orders" className="text-xs font-semibold text-teal hover:text-teal-2">
          Production orders →
        </Link>
      </div>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        <StatCard
          label="Average yield"
          value={percent(data.averageYieldPercent)}
          hint="Good output / total output"
          hintTone={num(data.averageYieldPercent) >= 95 ? "good" : "warn"}
        />
        <StatCard label="Orders produced" value={String(num(data.ordersProduced))} hint="Received or closed production orders" />
      </div>
      <Card>
        <h2 className="mb-3 text-[15px] font-semibold text-ink">Production yield by order</h2>
        <Table>
          <THead>
            <Th>Order</Th>
            <Th>Item</Th>
            <Th className="text-right">Planned</Th>
            <Th className="text-right">Good</Th>
            <Th className="text-right">Scrap</Th>
            <Th className="text-right">Yield</Th>
            <Th className="text-right">Standard cost</Th>
            <Th className="text-right">Actual cost</Th>
            <Th>Status</Th>
          </THead>
          <TBody>
            {data.orders.length === 0 && <EmptyRow colSpan={9} message="No production orders received yet." />}
            {data.orders.map((row) => (
              <Tr key={row.orderId}>
                <Td className="font-mono text-[11px] font-semibold text-ink">{row.orderNo}</Td>
                <Td className="text-xs">
                  <span className="font-mono text-[11px] font-semibold text-ink">{row.itemCode}</span> · {row.itemName}
                </Td>
                <Td className="text-right text-xs">{qty(row.quantityPlanned)}</Td>
                <Td className="text-right text-xs">{qty(row.quantityGood)}</Td>
                <Td className="text-right text-xs">{qty(row.quantityScrap)}</Td>
                <Td className="text-right text-xs font-semibold">{percent(row.yieldPercent)}</Td>
                <Td className="text-right text-xs">{money(row.standardTotalCost)}</Td>
                <Td className="text-right text-xs">{money(row.actualTotalCost)}</Td>
                <Td>
                  <Badge tone={statusTone(row.status)}>{humanize(row.status)}</Badge>
                </Td>
              </Tr>
            ))}
          </TBody>
        </Table>
      </Card>
    </div>
  );
}

function MaintenanceReport() {
  const query = useQuery({
    queryKey: ["reporting", "maintenance"],
    queryFn: () => unwrap<ReliabilityResponse>(api.GET("/api/v1/reporting/maintenance")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <Link to="/maintenance" className="text-xs font-semibold text-teal hover:text-teal-2">
        Maintenance board →
      </Link>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <StatCard
          label="Average availability"
          value={percent(data.averageAvailabilityPercent)}
          hint="Operating vs total time"
          hintTone={num(data.averageAvailabilityPercent) >= 90 ? "good" : "warn"}
        />
        <StatCard
          label="Preventive compliance"
          value={percent(data.preventiveCompliancePercent)}
          hint="PM completed on time"
          hintTone={num(data.preventiveCompliancePercent) >= 80 ? "good" : "warn"}
        />
        <StatCard label="Maintenance cost" value={money(data.totalMaintenanceCost)} hint="Work order + parts cost" />
        <StatCard label="Open work orders" value={String(num(data.openWorkOrders))} hint="Open or in progress" />
        <StatCard label="Total breakdowns" value={String(num(data.totalBreakdowns))} hint="Corrective failures" />
      </div>
      <Card>
        <h2 className="mb-3 text-[15px] font-semibold text-ink">Reliability by asset</h2>
        <Table>
          <THead>
            <Th>Asset</Th>
            <Th className="text-right">Operating h</Th>
            <Th className="text-right">Breakdowns</Th>
            <Th className="text-right">Downtime h</Th>
            <Th className="text-right">MTBF h</Th>
            <Th className="text-right">MTTR h</Th>
            <Th className="text-right">Availability</Th>
            <Th className="text-right">PM compliance</Th>
            <Th className="text-right">Maint. cost</Th>
          </THead>
          <TBody>
            {data.assets.length === 0 && <EmptyRow colSpan={9} message="No maintained assets." />}
            {data.assets.map((row) => (
              <Tr key={row.assetId}>
                <Td className="text-xs">
                  <span className="font-mono text-[11px] font-semibold text-ink">{row.assetCode}</span> · {row.assetName}
                </Td>
                <Td className="text-right text-xs">{num(row.operatingHours)}</Td>
                <Td className="text-right text-xs">{num(row.breakdowns)}</Td>
                <Td className="text-right text-xs">{num(row.downtimeHours)}</Td>
                <Td className="text-right text-xs">{row.mtbfHours == null ? "—" : num(row.mtbfHours)}</Td>
                <Td className="text-right text-xs">{num(row.mttrHours)}</Td>
                <Td className="text-right text-xs font-semibold">{percent(row.availabilityPercent)}</Td>
                <Td className="text-right text-xs">{percent(row.preventiveCompliancePercent)}</Td>
                <Td className="text-right text-xs">{money(row.maintenanceCost)}</Td>
              </Tr>
            ))}
          </TBody>
        </Table>
      </Card>
    </div>
  );
}

function QualityReport() {
  const query = useQuery({
    queryKey: ["reporting", "quality"],
    queryFn: () => unwrap<QualityAnalyticsResponse>(api.GET("/api/v1/reporting/quality")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <Link to="/quality/analytics" className="text-xs font-semibold text-teal hover:text-teal-2">
        Quality analytics →
      </Link>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Inspections" value={String(num(data.inspectionsTotal))} hint={`${num(data.inspectionsPassed)} passed`} />
        <StatCard
          label="Pass rate"
          value={percent(data.passRatePercent)}
          hint="Accepted dispositions / inspections"
          hintTone={num(data.passRatePercent) >= 90 ? "good" : "warn"}
        />
        <StatCard label="Open NCMs" value={String(num(data.openNcms))} hint="Not yet closed" hintTone={num(data.openNcms) > 0 ? "bad" : "good"} />
        <StatCard
          label="CAPA closure rate"
          value={percent(data.capaClosureRatePercent)}
          hint={`${num(data.capasClosed)}/${num(data.capasTotal)} actions closed`}
          hintTone={num(data.capaClosureRatePercent) >= 80 ? "good" : "warn"}
        />
      </div>
      <Card>
        <h2 className="mb-3 text-[15px] font-semibold text-ink">Defect Pareto</h2>
        <Table>
          <THead>
            <Th>Defect code</Th>
            <Th>Defect name</Th>
            <Th className="text-right">Count</Th>
            <Th className="text-right">Share</Th>
            <Th className="text-right">Cumulative</Th>
          </THead>
          <TBody>
            {data.pareto.length === 0 && <EmptyRow colSpan={5} message="No NCMs recorded yet." />}
            {data.pareto.map((row) => (
              <Tr key={row.defectCode}>
                <Td className="font-mono text-[11px] font-semibold text-ink">{row.defectCode}</Td>
                <Td className="text-xs">{row.defectName}</Td>
                <Td className="text-right text-xs">{num(row.count)}</Td>
                <Td className="text-right text-xs">{percent(row.percent)}</Td>
                <Td className="text-right text-xs">{percent(row.cumulativePercent)}</Td>
              </Tr>
            ))}
          </TBody>
        </Table>
      </Card>
    </div>
  );
}

function TraceReport() {
  const query = useQuery({
    queryKey: ["reporting", "trace"],
    queryFn: () => unwrap<ControlTowerResponse>(api.GET("/api/v1/reporting/trace")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-2">
        <Badge>{data.routeCode} · {data.routeName}</Badge>
        <Badge>Generated {formatDateTime(data.generatedAt)}</Badge>
        <Link to="/trace" className="text-xs font-semibold text-teal hover:text-teal-2">
          Trace control tower →
        </Link>
      </div>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <StatCard label="Total units" value={String(num(data.kpis.totalUnits))} hint="Tracked units on route" />
        <StatCard label="WIP units" value={String(num(data.kpis.wipUnits))} hint="In progress on route" />
        <StatCard
          label="Open exceptions"
          value={String(num(data.kpis.openExceptions))}
          hint="Unresolved scan exceptions"
          hintTone={num(data.kpis.openExceptions) > 0 ? "bad" : "good"}
        />
        <StatCard label="Active holds" value={String(num(data.kpis.activeHolds))} hint="Units on hold" hintTone={num(data.kpis.activeHolds) > 0 ? "warn" : "good"} />
        <StatCard label="Scans today" value={String(num(data.kpis.scansToday))} hint={`${num(data.kpis.duplicateRejections)} duplicate rejections`} />
      </div>
      <div className="grid gap-5 xl:grid-cols-2">
        <Card>
          <h2 className="mb-3 text-[15px] font-semibold text-ink">Stage funnel</h2>
          <Table>
            <THead>
              <Th>Stage</Th>
              <Th className="text-right">In</Th>
              <Th className="text-right">Out</Th>
              <Th className="text-right">WIP</Th>
              <Th className="text-right">Holds</Th>
            </THead>
            <TBody>
              {data.stages.length === 0 && <EmptyRow colSpan={5} message="No route stages." />}
              {data.stages.map((stage) => (
                <Tr key={stage.stageCode}>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{stage.stageCode}</span> · {stage.stageName}
                  </Td>
                  <Td className="text-right text-xs">{num(stage.inCount)}</Td>
                  <Td className="text-right text-xs">{num(stage.outCount)}</Td>
                  <Td className="text-right text-xs">{num(stage.wip)}</Td>
                  <Td className="text-right text-xs">{num(stage.holdCount)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        </Card>
        <Card>
          <h2 className="mb-3 text-[15px] font-semibold text-ink">Stage reconciliation</h2>
          <Table>
            <THead>
              <Th>Stage</Th>
              <Th className="text-right">In</Th>
              <Th className="text-right">Out</Th>
              <Th className="text-right">WIP</Th>
              <Th className="text-right">Variance</Th>
            </THead>
            <TBody>
              {data.reconciliation.length === 0 && <EmptyRow colSpan={5} message="No reconciliation rows." />}
              {data.reconciliation.map((row) => (
                <Tr key={row.stageCode}>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{row.stageCode}</span> · {row.stageName}
                  </Td>
                  <Td className="text-right text-xs">{num(row.inCount)}</Td>
                  <Td className="text-right text-xs">{num(row.outCount)}</Td>
                  <Td className="text-right text-xs">{num(row.wip)}</Td>
                  <Td className="text-right text-xs">
                    <Badge tone={num(row.variance) === 0 ? "good" : "bad"}>{num(row.variance)}</Badge>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        </Card>
      </div>
    </div>
  );
}

function ArAgeingReport() {
  const query = useQuery({
    queryKey: ["reporting", "ar-ageing"],
    queryFn: () => unwrap<ArAgeingResponse>(api.GET("/api/v1/reporting/ar-ageing")),
  });
  if (query.isLoading) return <LoadingText />;
  if (query.isError) return <ErrorText message={errorMessage(query.error)} />;
  const data = query.data;
  if (!data) return null;
  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center gap-2">
        <Badge>Generated {formatDateTime(data.generatedAt)}</Badge>
        <Link to="/sales/collections" className="text-xs font-semibold text-teal hover:text-teal-2">
          Collections & AR →
        </Link>
      </div>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        <StatCard
          label="Total outstanding"
          value={money(data.totalOutstanding)}
          hint="Open customer receivable"
          hintTone={num(data.totalOutstanding) > 0 ? "warn" : "good"}
        />
        <StatCard label="Customers with balance" value={String(data.rows.length)} hint="Rows in ageing report" />
      </div>
      <Card>
        <h2 className="mb-3 text-[15px] font-semibold text-ink">AR ageing by customer</h2>
        <Table>
          <THead>
            <Th>Customer</Th>
            <Th className="text-right">0–30 days</Th>
            <Th className="text-right">31–60 days</Th>
            <Th className="text-right">61–90 days</Th>
            <Th className="text-right">90+ days</Th>
            <Th className="text-right">Total</Th>
          </THead>
          <TBody>
            {data.rows.length === 0 && <EmptyRow colSpan={6} message="No outstanding receivables." />}
            {data.rows.map((row) => (
              <Tr key={row.customerId}>
                <Td className="text-xs">
                  <span className="font-mono text-[11px] font-semibold text-ink">{row.customerCode}</span> · {row.customerName}
                </Td>
                <Td className="text-right text-xs">{money(row.bucket0To30)}</Td>
                <Td className="text-right text-xs">{money(row.bucket31To60)}</Td>
                <Td className="text-right text-xs">{money(row.bucket61To90)}</Td>
                <Td className="text-right text-xs">{money(row.bucketOver90)}</Td>
                <Td className="text-right text-xs font-semibold">{money(row.total)}</Td>
              </Tr>
            ))}
          </TBody>
        </Table>
      </Card>
    </div>
  );
}
