import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useSearchParams } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select, StatCard, SuccessText } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type BomResponse,
  type CostRollupResponse,
  type ProductionOrderResponse,
  type ProductionVarianceResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, qty } from "../lib/ops";

export function ProductionCostingPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("production.order.read") || hasPermission("production.bom.manage") || hasPermission("production.order.manage");
  if (!allowed) {
    return <NoAccess permission="production.order.read" />;
  }
  return <CostingContent />;
}

function varianceTone(value: number): "good" | "bad" | "neutral" {
  if (value > 0.0001) {
    return "good";
  }
  if (value < -0.0001) {
    return "bad";
  }
  return "neutral";
}

function varianceLabel(value: number): string {
  const tone = varianceTone(value);
  return tone === "good" ? "Favourable" : tone === "bad" ? "Unfavourable" : "On standard";
}

function varianceClass(value: number): string {
  const tone = varianceTone(value);
  return tone === "good" ? "text-success" : tone === "bad" ? "text-danger" : "text-ink";
}

function signedMoney(value: number): string {
  const sign = value > 0.0001 ? "+" : value < -0.0001 ? "−" : "";
  return `${sign}${money(Math.abs(value))}`;
}

function CostingContent() {
  const { hasPermission } = useAuth();
  const canRollUp = hasPermission("production.bom.manage");
  const queryClient = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const [rollingId, setRollingId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const orders = useQuery({
    queryKey: ["production", "orders"],
    queryFn: () => unwrap<ProductionOrderResponse[]>(api.GET("/api/v1/production/orders")),
    refetchInterval: 20_000,
  });
  const boms = useQuery({
    queryKey: ["production", "boms"],
    queryFn: () => unwrap<BomResponse[]>(api.GET("/api/v1/production/boms")),
  });

  const orderList = orders.data ?? [];
  const requestedOrderId = searchParams.get("orderId") ?? "";
  const effectiveOrderId = orderList.some((order) => order.id === requestedOrderId)
    ? requestedOrderId
    : (orderList[0]?.id ?? "");

  const variance = useQuery({
    queryKey: ["production", "variance", effectiveOrderId],
    enabled: Boolean(effectiveOrderId),
    queryFn: () =>
      unwrap<ProductionVarianceResponse>(
        api.GET("/api/v1/production/orders/{id}/variance", { params: { path: { id: effectiveOrderId } } }),
      ),
  });

  async function rollUp(bom: BomResponse) {
    setRollingId(bom.id);
    setError(null);
    setSuccess(null);
    try {
      const rollup = await unwrap<CostRollupResponse>(
        api.POST("/api/v1/production/boms/{id}/roll-up", { params: { path: { id: bom.id } } }),
      );
      setSuccess(
        `Standard cost for ${rollup.bomCode} rolled up: material ${money(rollup.materialCost)}, labour ${money(rollup.labourCost)}, overhead ${money(rollup.overheadCost)}, total ${money(rollup.totalCost)} per unit.`,
      );
      void queryClient.invalidateQueries({ queryKey: ["production"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setRollingId(null);
    }
  }

  const bomList = boms.data ?? [];
  const v = variance.data;
  const varianceTiles = v
    ? [
        { label: "Material variance", value: num(v.materialVariance), hint: `Price ${signedMoney(num(v.priceVariance))} · Usage ${signedMoney(num(v.usageVariance))}` },
        { label: "Price variance", value: num(v.priceVariance), hint: "(std unit cost − actual unit cost) × actual qty" },
        { label: "Usage variance", value: num(v.usageVariance), hint: "Std unit cost × (std qty for output − actual qty)" },
        { label: "Yield variance", value: num(v.yieldVariance), hint: "Scrap above the BOM allowance" },
        { label: "Labour variance", value: num(v.labourVariance), hint: `Standard ${money(v.standardLabourForOutput)} vs actual ${money(v.actualLabourCost)}` },
        { label: "Overhead variance", value: num(v.overheadVariance), hint: `Standard ${money(v.standardOverheadForOutput)} vs actual ${money(v.actualOverheadCost)}` },
        { label: "Rate variance", value: num(v.rateVariance), hint: "Labour + overhead absorbed vs actual" },
      ]
    : [];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Costing & Variance"
        subtitle="Recursive standard cost roll-up and order-level material, yield, labour and overhead variance (standard − actual; positive is favourable)"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        <div className="mb-3">
          <h2 className="text-[15px] font-semibold text-ink">Standard cost roll-up</h2>
          <p className="mt-0.5 text-xs text-muted">Sub-assembly standard costs are rolled into parent BOMs recursively</p>
        </div>
        {boms.isLoading && <LoadingText />}
        {boms.isError && <ErrorText message={errorMessage(boms.error)} />}
        {boms.data && (
          <Table>
            <THead>
              <Th>BOM</Th>
              <Th>Product</Th>
              <Th className="text-right">Material</Th>
              <Th className="text-right">Labour</Th>
              <Th className="text-right">Overhead</Th>
              <Th className="text-right">Total / unit</Th>
              <Th>Rolled up</Th>
              <Th>Actions</Th>
            </THead>
            <TBody>
              {bomList.length === 0 && <EmptyRow colSpan={8} message="No bills of material yet." />}
              {bomList.map((bom) => (
                <Tr key={bom.id}>
                  <Td>
                    <div className="font-mono text-xs font-semibold text-ink">{bom.code}</div>
                    <div className="mt-0.5 text-[11px] text-muted">{bom.name}</div>
                  </Td>
                  <Td className="text-xs">
                    <div className="font-medium text-ink">{bom.productItemName}</div>
                    <div className="mt-0.5 font-mono text-[11px] text-muted">{bom.productItemCode}</div>
                  </Td>
                  <Td className="whitespace-nowrap text-right text-xs">{money(bom.standardMaterialCost)}</Td>
                  <Td className="whitespace-nowrap text-right text-xs">{money(bom.standardLabourCost)}</Td>
                  <Td className="whitespace-nowrap text-right text-xs">{money(bom.standardOverheadCost)}</Td>
                  <Td className="whitespace-nowrap text-right text-xs font-semibold text-ink">{money(bom.standardTotalCost)}</Td>
                  <Td className="whitespace-nowrap text-[11px] text-muted">{bom.rolledUpAt ? formatDateTime(bom.rolledUpAt) : "Not rolled up"}</Td>
                  <Td>
                    {canRollUp && (
                      <Button size="sm" disabled={rollingId === bom.id} onClick={() => void rollUp(bom)}>
                        {rollingId === bom.id ? "Rolling…" : "Roll up"}
                      </Button>
                    )}
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      <Card>
        <div className="mb-3 flex flex-wrap items-end justify-between gap-3">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Production order variance</h2>
            <p className="mt-0.5 text-xs text-muted">Actual material issue cost, contested output and scrap vs the standards snapshotted at release</p>
          </div>
          {orderList.length > 0 && (
            <label className="block min-w-[260px] text-sm">
              <span className="mb-1 block text-xs text-ink-2">Production order</span>
              <Select
                aria-label="Production order"
                value={effectiveOrderId}
                onChange={(event) => setSearchParams(event.target.value ? { orderId: event.target.value } : {})}
              >
                {orderList.map((order) => (
                  <option key={order.id} value={order.id}>
                    {order.orderNo} · {order.itemName} ({humanize(order.status)})
                  </option>
                ))}
              </Select>
            </label>
          )}
        </div>
        {orders.isLoading && <LoadingText />}
        {orders.isError && <ErrorText message={errorMessage(orders.error)} />}
        {orders.data && orderList.length === 0 && (
          <p className="text-sm text-muted">No production orders yet. Create an order on the Production Orders screen to analyse its variance.</p>
        )}
        {variance.isLoading && <LoadingText />}
        {variance.isError && <ErrorText message={errorMessage(variance.error)} />}
        {v && (
          <div className="space-y-4">
            <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
              <StatCard
                label="Standard cost / unit"
                value={money(v.standardCostPerUnit)}
                hint={`Mat ${money(v.standardMaterialPerUnit)} · Lab ${money(v.standardLabourPerUnit)} · OH ${money(v.standardOverheadPerUnit)}`}
              />
              <StatCard
                label="Standard for output"
                value={money(v.standardTotalForOutput)}
                hint={`${qty(v.quantityGood)} good + ${qty(v.quantityScrap)} scrap (${qty(v.scrapAllowancePercent)}% allowance)`}
              />
              <StatCard
                label="Actual total cost"
                value={money(v.actualTotalCost)}
                hint={`Mat ${money(v.actualMaterialCost)} · Lab ${money(v.actualLabourCost)} · OH ${money(v.actualOverheadCost)}`}
              />
              <StatCard
                label="Total variance"
                value={signedMoney(num(v.totalVariance))}
                hint={
                  <span className="inline-flex items-center gap-2">
                    <Badge tone={varianceTone(num(v.totalVariance))}>{varianceLabel(num(v.totalVariance))}</Badge>
                    <span>{v.orderNo} · {humanize(v.status)}</span>
                  </span>
                }
                valueClassName={varianceClass(num(v.totalVariance))}
              />
            </div>

            <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
              {varianceTiles.map((tile) => (
                <div key={tile.label} className="rounded-md border border-line bg-paper/60 px-3 py-2.5">
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[11px] font-semibold uppercase tracking-wide text-muted">{tile.label}</span>
                    <Badge tone={varianceTone(tile.value)}>{varianceLabel(tile.value)}</Badge>
                  </div>
                  <div className={`mt-1 text-lg font-bold ${varianceClass(tile.value)}`}>{signedMoney(tile.value)}</div>
                  <div className="mt-0.5 text-[11px] text-muted">{tile.hint}</div>
                </div>
              ))}
            </div>

            <div>
              <h3 className="mb-2 text-[13px] font-semibold text-ink">Material variance detail</h3>
              <Table>
                <THead>
                  <Th>Item</Th>
                  <Th className="text-right">Std qty / actual qty</Th>
                  <Th className="text-right">Std qty for output</Th>
                  <Th className="text-right">Std unit cost</Th>
                  <Th className="text-right">Actual unit cost</Th>
                  <Th className="text-right">Std / actual cost</Th>
                  <Th className="text-right">Price var</Th>
                  <Th className="text-right">Usage var</Th>
                  <Th className="text-right">Total var</Th>
                </THead>
                <TBody>
                  {v.lines.length === 0 && <EmptyRow colSpan={9} message="No material lines on this order." />}
                  {v.lines.map((line) => {
                    const price = num(line.priceVariance);
                    const usage = num(line.usageVariance);
                    const total = num(line.totalVariance);
                    return (
                      <Tr key={line.itemId}>
                        <Td>
                          <div className="text-xs font-medium text-ink">{line.itemName}</div>
                          <div className="mt-0.5 font-mono text-[11px] text-muted">{line.itemCode}</div>
                        </Td>
                        <Td className="whitespace-nowrap text-right text-xs">
                          {qty(line.standardQty)} / {qty(line.actualQty)}
                        </Td>
                        <Td className="whitespace-nowrap text-right text-xs">{qty(line.standardQtyForOutput)}</Td>
                        <Td className="whitespace-nowrap text-right text-xs">{money(line.standardUnitCost)}</Td>
                        <Td className="whitespace-nowrap text-right text-xs">{money(line.actualUnitCost)}</Td>
                        <Td className="whitespace-nowrap text-right text-xs">
                          {money(line.standardCostForOutput)} / {money(line.actualCost)}
                        </Td>
                        <Td className={`whitespace-nowrap text-right text-xs font-semibold ${varianceClass(price)}`}>{signedMoney(price)}</Td>
                        <Td className={`whitespace-nowrap text-right text-xs font-semibold ${varianceClass(usage)}`}>{signedMoney(usage)}</Td>
                        <Td className={`whitespace-nowrap text-right text-xs font-semibold ${varianceClass(total)}`}>{signedMoney(total)}</Td>
                      </Tr>
                    );
                  })}
                </TBody>
              </Table>
            </div>
            <p className="text-xs leading-relaxed text-muted">
              Variance = standard − actual; positive is favourable and negative is unfavourable. Price variance = (standard unit cost − actual
              unit cost) × actual quantity; usage variance = standard unit cost × (standard quantity for output − actual quantity). Yield variance
              isolates scrap above the BOM allowance.
            </p>
          </div>
        )}
      </Card>
    </div>
  );
}
