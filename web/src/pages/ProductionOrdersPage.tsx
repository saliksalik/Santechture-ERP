import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type BomResponse,
  type MesPostbackResponse,
  type OeeRowResponse,
  type ProductionOrderResponse,
  type WarehouseNode,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { flattenLocations, type BinOption, type StoreOption } from "../lib/inventory";
import { humanize, money, num, qty, statusTone } from "../lib/ops";

export function ProductionOrdersPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("production.order.read") || hasPermission("production.order.manage") || hasPermission("production.bom.manage");
  if (!allowed) {
    return <NoAccess permission="production.order.read" />;
  }
  return <OrdersContent />;
}

function OrdersContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("production.order.manage");
  const queryClient = useQueryClient();
  const [newOpen, setNewOpen] = useState(false);
  const [receiveOrder, setReceiveOrder] = useState<ProductionOrderResponse | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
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
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });
  const oee = useQuery({
    queryKey: ["production", "oee"],
    queryFn: () => unwrap<OeeRowResponse[]>(api.GET("/api/v1/production/oee")),
    refetchInterval: 20_000,
  });
  const postbacks = useQuery({
    queryKey: ["production", "mes-postbacks"],
    queryFn: () => unwrap<MesPostbackResponse[]>(api.GET("/api/v1/production/mes-postbacks")),
    refetchInterval: 20_000,
  });

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["production"] });
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
  }

  const list = orders.data ?? [];
  const oeeRows = oee.data ?? [];
  const avgOee = oeeRows.length > 0 ? oeeRows.reduce((sum, row) => sum + num(row.oeePercent), 0) / oeeRows.length : null;
  const plannedCount = list.filter((order) => order.status === "planned").length;
  const activeCount = list.filter((order) => order.status === "released" || order.status === "in_progress").length;
  const finishedCount = list.filter((order) => order.status === "received" || order.status === "closed").length;

  async function runAction(order: ProductionOrderResponse, action: "release" | "issue" | "close") {
    setBusyId(order.id);
    setError(null);
    setSuccess(null);
    try {
      if (action === "release") {
        const updated = await unwrap<ProductionOrderResponse>(api.POST("/api/v1/production/orders/{id}/release", { params: { path: { id: order.id } } }));
        setSuccess(`Production order ${updated.orderNo} released.`);
      } else if (action === "issue") {
        const updated = await unwrap<ProductionOrderResponse>(api.POST("/api/v1/production/orders/{id}/issue-materials", { params: { path: { id: order.id } } }));
        setSuccess(`Materials issued for ${updated.orderNo} (${money(updated.actualMaterialCost)}).`);
      } else {
        const updated = await unwrap<ProductionOrderResponse>(api.POST("/api/v1/production/orders/{id}/close", { params: { path: { id: order.id } } }));
        setSuccess(`Production order ${updated.orderNo} closed.`);
      }
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  async function confirmOperations(order: ProductionOrderResponse) {
    setBusyId(order.id);
    setError(null);
    setSuccess(null);
    try {
      const pending = order.operations.filter((operation) => operation.status !== "done");
      for (const operation of pending) {
        await unwrap<ProductionOrderResponse>(
          api.POST("/api/v1/production/orders/{id}/operations/{operationId}/confirm", {
            params: { path: { id: order.id, operationId: operation.id } },
            body: { actualMinutes: null },
          }),
        );
      }
      setSuccess(`Confirmed ${pending.length} operation${pending.length === 1 ? "" : "s"} for ${order.orderNo}.`);
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  const stores = flattenLocations(locations.data).stores;
  const bins = flattenLocations(locations.data).bins;

  return (
    <div className="space-y-5">
      <PageHeader
        title="Production Orders"
        subtitle="Release build orders, issue FIFO materials to WIP, confirm operations, capture output & scrap, and read MES-lite OEE telemetry"
        actions={canManage ? <Button onClick={() => setNewOpen(true)}>New production order</Button> : undefined}
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Planned orders" value={String(plannedCount)} hint="Waiting for release" />
        <StatCard label="Released / in progress" value={String(activeCount)} hint="Materials, operations and output" />
        <StatCard label="Received / closed" value={String(finishedCount)} hint="Output posted to finished goods" />
        <StatCard label="Average OEE-lite" value={avgOee === null ? "-" : `${avgOee.toFixed(1)}%`} hint="From MES postbacks" />
      </div>

      <div className="grid gap-5 xl:grid-cols-3">
        <Card className="xl:col-span-2">
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Production order lifecycle</h2>
              <p className="mt-0.5 text-xs text-muted">Planned → Released → In Progress → Received → Closed</p>
            </div>
            <Badge>{list.length} order{list.length === 1 ? "" : "s"}</Badge>
          </div>
          {orders.isLoading && <LoadingText />}
          {orders.isError && <ErrorText message={errorMessage(orders.error)} />}
          {orders.data && (
            <Table>
              <THead>
                <Th>Order</Th>
                <Th>Product / route</Th>
                <Th>Qty</Th>
                <Th>Status</Th>
                <Th>Cost</Th>
                <Th>Actions</Th>
              </THead>
              <TBody>
                {list.length === 0 && <EmptyRow colSpan={6} message="No production orders yet. Create one from a BOM." />}
                {list.map((order) => {
                  const materialsIssued = order.materials.every((material) => num(material.issuedQuantity) >= num(material.requiredQuantity) - 0.0001);
                  const allOperationsDone = order.operations.every((operation) => operation.status === "done");
                  const busy = busyId === order.id;
                  return (
                    <Tr key={order.id}>
                      <Td>
                        <div className="font-mono text-xs font-semibold text-ink">{order.orderNo}</div>
                        <div className="mt-0.5 text-[11px] text-muted">
                          {order.bomCode} · {formatDateTime(order.createdAt)}
                        </div>
                      </Td>
                      <Td>
                        <div className="font-medium text-ink">{order.itemName}</div>
                        <div className="mt-0.5 text-[11px] text-muted">
                          {order.itemCode} · {order.route} · {order.storeCode}/{order.binCode}
                        </div>
                      </Td>
                      <Td className="whitespace-nowrap text-xs">
                        <div className="font-semibold text-ink">
                          {qty(order.quantityGood)} / {qty(order.quantityPlanned)}
                        </div>
                        {num(order.quantityScrap) > 0 && <div className="mt-0.5 text-[11px] text-warn">Scrap {qty(order.quantityScrap)}</div>}
                      </Td>
                      <Td>
                        <Badge tone={statusTone(order.status)}>{humanize(order.status)}</Badge>
                      </Td>
                      <Td className="whitespace-nowrap text-xs">
                        <div className="font-medium text-ink">{money(order.actualTotalCost)}</div>
                        <div className="mt-0.5 text-[11px] text-muted">Std {money(order.standardTotalCost)}/unit</div>
                      </Td>
                      <Td>
                        <div className="flex flex-wrap items-center gap-1.5">
                          {canManage && order.status === "planned" && (
                            <Button size="sm" disabled={busy} onClick={() => void runAction(order, "release")}>
                              {busy ? "Working…" : "Release"}
                            </Button>
                          )}
                          {canManage && (order.status === "released" || order.status === "in_progress") && !materialsIssued && (
                            <Button size="sm" disabled={busy} onClick={() => void runAction(order, "issue")}>
                              {busy ? "Working…" : "Issue materials"}
                            </Button>
                          )}
                          {canManage && (order.status === "released" || order.status === "in_progress") && materialsIssued && !allOperationsDone && (
                            <Button size="sm" disabled={busy} onClick={() => void confirmOperations(order)}>
                              {busy ? "Working…" : "Confirm operations"}
                            </Button>
                          )}
                          {canManage && (order.status === "released" || order.status === "in_progress") && materialsIssued && allOperationsDone && (
                            <Button size="sm" disabled={busy} onClick={() => setReceiveOrder(order)}>
                              Receive output
                            </Button>
                          )}
                          {canManage && order.status === "received" && (
                            <Button size="sm" variant="secondary" disabled={busy} onClick={() => void runAction(order, "close")}>
                              {busy ? "Working…" : "Close"}
                            </Button>
                          )}
                          <Link
                            to={`/production/costing?orderId=${order.id}`}
                            className="inline-flex items-center rounded-md px-2 py-1 text-xs font-semibold text-teal transition hover:bg-teal-soft"
                          >
                            Variance
                          </Link>
                        </div>
                      </Td>
                    </Tr>
                  );
                })}
              </TBody>
            </Table>
          )}
        </Card>

        <div className="space-y-5">
          <Card>
            <div className="mb-3">
              <h2 className="text-[15px] font-semibold text-ink">OEE-lite · MES postback</h2>
              <p className="mt-0.5 text-xs text-muted">Availability × quality from crew postbacks per work order</p>
            </div>
            {oee.isLoading && <LoadingText />}
            {oee.isError && <ErrorText message={errorMessage(oee.error)} />}
            {oee.data && oeeRows.length === 0 && <p className="text-sm text-muted">No MES postbacks recorded yet.</p>}
            {oeeRows.length > 0 && (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[360px] text-left text-xs">
                  <thead className="text-[10px] uppercase tracking-wide text-muted">
                    <tr>
                      <th className="py-1.5 pr-2 font-semibold">Order / crew</th>
                      <th className="py-1.5 pr-2 font-semibold">Good / reject</th>
                      <th className="py-1.5 pr-2 font-semibold">Downtime</th>
                      <th className="py-1.5 text-right font-semibold">OEE</th>
                    </tr>
                  </thead>
                  <tbody>
                    {oeeRows.map((row) => (
                      <tr key={`${row.productionOrderId}-${row.crew}`} className="border-t border-line/70">
                        <td className="py-2 pr-2">
                          <div className="font-mono text-[11px] font-semibold text-ink">{row.orderNo}</div>
                          <div className="text-[11px] text-muted">{row.crew}</div>
                        </td>
                        <td className="py-2 pr-2 text-ink-2">
                          {row.goodCount} / {row.rejectCount}
                        </td>
                        <td className="py-2 pr-2 text-ink-2">{qty(row.downtimeMinutes)} min</td>
                        <td className="py-2 text-right font-semibold text-ink">{num(row.oeePercent).toFixed(1)}%</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
            <p className="mt-3 text-[11px] leading-relaxed text-muted">
              Device endpoint: <span className="font-mono">POST /api/v1/mes/postback</span> with header{" "}
              <span className="font-mono">X-Api-Key</span> (scope <span className="font-mono">mes.postback</span>).
            </p>
          </Card>

          <Card>
            <h2 className="text-[15px] font-semibold text-ink">Recent MES postbacks</h2>
            <p className="mt-0.5 text-xs text-muted">Latest crew good/reject counts and downtime minutes</p>
            {postbacks.isLoading && <LoadingText />}
            {postbacks.data && postbacks.data.length === 0 && <p className="mt-3 text-sm text-muted">No postbacks yet.</p>}
            {postbacks.data && postbacks.data.length > 0 && (
              <ul className="mt-3 space-y-2.5">
                {postbacks.data.slice(0, 6).map((postback) => (
                  <li key={postback.id} className="rounded-md border border-line bg-paper/60 px-3 py-2 text-xs">
                    <div className="flex items-center justify-between gap-2">
                      <span className="font-mono font-semibold text-ink">{postback.orderNo}</span>
                      <span className="text-muted">{postback.crew}</span>
                    </div>
                    <div className="mt-1 flex flex-wrap items-center gap-x-3 gap-y-1 text-[11px] text-ink-2">
                      <span>Good {postback.goodCount}</span>
                      <span>Reject {postback.rejectCount}</span>
                      <span>Downtime {qty(postback.downtimeMinutes)} min</span>
                      <span className="text-muted">{formatDateTime(postback.recordedAt)}</span>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        </div>
      </div>

      {newOpen && (
        <NewOrderModal
          boms={boms.data ?? []}
          stores={stores}
          bins={bins}
          onClose={() => setNewOpen(false)}
          onDone={(message) => {
            setNewOpen(false);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
      {receiveOrder && (
        <ReceiveModal
          order={receiveOrder}
          onClose={() => setReceiveOrder(null)}
          onDone={(message) => {
            setReceiveOrder(null);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function NewOrderModal({
  boms,
  stores,
  bins,
  onClose,
  onDone,
}: {
  boms: BomResponse[];
  stores: StoreOption[];
  bins: BinOption[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const activeBoms = boms.filter((bom) => bom.isActive);
  const [bomId, setBomId] = useState(activeBoms[0]?.id ?? "");
  const [quantity, setQuantity] = useState("1");
  const [storeId, setStoreId] = useState(stores[0]?.id ?? "");
  const storeBins = bins.filter((bin) => bin.storeId === storeId);
  const [binId, setBinId] = useState(storeBins[0]?.id ?? "");
  const [costCentre, setCostCentre] = useState("CC-OPS");
  const [dueDate, setDueDate] = useState("");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!bomId || !storeId || !binId) {
      setError("Select a BOM, store and bin.");
      return;
    }
    if (!(Number(quantity) > 0)) {
      setError("Quantity must be greater than zero.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<ProductionOrderResponse>(
        api.POST("/api/v1/production/orders", {
          body: {
            bomId,
            quantityPlanned: Number(quantity),
            storeId,
            binId,
            costCentre: costCentre.trim() || null,
            dueDate: dueDate || null,
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(`Production order ${created.orderNo} created as planned.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New production order"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy || activeBoms.length === 0}>
            {busy ? "Saving…" : "Create order"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">BOM</span>
          <Select value={bomId} onChange={(event) => setBomId(event.target.value)}>
            {activeBoms.length === 0 && <option value="">No active BOMs</option>}
            {activeBoms.map((bom) => (
              <option key={bom.id} value={bom.id}>
                {bom.code} · {bom.productItemName} ({bom.route})
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Quantity</span>
          <TextInput type="number" min="0" step="0.01" value={quantity} onChange={(event) => setQuantity(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Cost centre</span>
          <TextInput value={costCentre} onChange={(event) => setCostCentre(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Store</span>
          <Select
            value={storeId}
            onChange={(event) => {
              setStoreId(event.target.value);
              const nextBin = bins.find((bin) => bin.storeId === event.target.value);
              setBinId(nextBin?.id ?? "");
            }}
          >
            {stores.map((store) => (
              <option key={store.id} value={store.id}>
                {store.code} · {store.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Bin</span>
          <Select value={binId} onChange={(event) => setBinId(event.target.value)}>
            {storeBins.map((bin) => (
              <option key={bin.id} value={bin.id}>
                {bin.code} · {bin.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Due date</span>
          <TextInput type="date" value={dueDate} onChange={(event) => setDueDate(event.target.value)} />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional build instructions" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}

function ReceiveModal({
  order,
  onClose,
  onDone,
}: {
  order: ProductionOrderResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [goodQuantity, setGoodQuantity] = useState(String(num(order.quantityPlanned)));
  const [scrapQuantity, setScrapQuantity] = useState("0");
  const [batchNo, setBatchNo] = useState("");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const received = await unwrap<ProductionOrderResponse>(
        api.POST("/api/v1/production/orders/{id}/receive", {
          params: { path: { id: order.id } },
          body: {
            goodQuantity: Number(goodQuantity),
            scrapQuantity: Number(scrapQuantity),
            batchNo: batchNo.trim() || null,
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(`Production order ${received.orderNo} received (${qty(received.quantityGood)} good, ${qty(received.quantityScrap)} scrap).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Receive output - ${order.orderNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Posting…" : "Receive output"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        Output is received into {order.storeCode}/{order.binCode} at actual production cost and posted to Finished Goods / WIP.
      </p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Good quantity</span>
          <TextInput type="number" min="0" step="0.01" value={goodQuantity} onChange={(event) => setGoodQuantity(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Scrap quantity</span>
          <TextInput type="number" min="0" step="0.01" value={scrapQuantity} onChange={(event) => setScrapQuantity(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Batch number</span>
          <TextInput value={batchNo} onChange={(event) => setBatchNo(event.target.value)} placeholder="e.g. LOT-P3-01" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional yield remarks" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}
