import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type GoodsReceiptResponse,
  type GoodsReturnResponse,
  type PurchaseOrderResponse,
  type StockOnHandRow,
  type WarehouseNode,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { flattenLocations } from "../lib/inventory";
import { dateOnly, humanize, money, num, qty, statusTone } from "../lib/ops";

type ReceiptLineDraft = {
  orderLineId: string;
  itemCode: string;
  itemName: string;
  uom: string;
  remaining: number;
  quantity: string;
  batchNo: string;
  expiryDate: string;
  qcHold: boolean;
};

export function ProcurementGoodsReceiptsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("procurement.grn.post") ||
    hasPermission("procurement.po.create") ||
    hasPermission("procurement.invoice.capture") ||
    hasPermission("finance.gl.read");
  if (!allowed) {
    return <NoAccess permission="procurement.grn.post" />;
  }
  return <GoodsReceiptsContent />;
}

function GoodsReceiptsContent() {
  const { hasPermission } = useAuth();
  const canPost = hasPermission("procurement.grn.post");
  const canReadStock = hasPermission("inventory.stock.read");
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [viewReceipt, setViewReceipt] = useState<GoodsReceiptResponse | null>(null);

  // Goods receipt form
  const [orderId, setOrderId] = useState("");
  const [storeId, setStoreId] = useState("");
  const [binId, setBinId] = useState("");
  const [notes, setNotes] = useState("");
  const [lineDrafts, setLineDrafts] = useState<ReceiptLineDraft[]>([]);
  const [busy, setBusy] = useState(false);

  // Return form
  const [returnOrderId, setReturnOrderId] = useState("");
  const [returnItemId, setReturnItemId] = useState("");
  const [returnStoreId, setReturnStoreId] = useState("");
  const [returnBinId, setReturnBinId] = useState("");
  const [returnBatchKey, setReturnBatchKey] = useState("");
  const [returnQuantity, setReturnQuantity] = useState("1");
  const [returnReason, setReturnReason] = useState("");
  const [returnBusy, setReturnBusy] = useState(false);
  const [returnError, setReturnError] = useState<string | null>(null);

  const receipts = useQuery({
    queryKey: ["procurement", "goods-receipts"],
    queryFn: () => unwrap<GoodsReceiptResponse[]>(api.GET("/api/v1/procurement/goods-receipts")),
  });
  const returns = useQuery({
    queryKey: ["procurement", "goods-returns"],
    queryFn: () => unwrap<GoodsReturnResponse[]>(api.GET("/api/v1/procurement/goods-returns")),
  });
  const orders = useQuery({
    queryKey: ["procurement", "purchase-orders"],
    queryFn: () => unwrap<PurchaseOrderResponse[]>(api.GET("/api/v1/procurement/purchase-orders")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });

  const { stores, bins } = flattenLocations(locations.data);
  const storeMap = new Map(stores.map((store) => [store.id, store]));
  const binMap = new Map(bins.map((bin) => [bin.id, bin]));
  const receivableOrders = (orders.data ?? []).filter((order) => order.status === "confirmed" || order.status === "partially_received");
  const returnableOrders = (orders.data ?? []).filter(
    (order) => (order.status === "confirmed" || order.status === "partially_received" || order.status === "received") && order.lines.some((line) => num(line.receivedQuantity) > 0),
  );
  const selectedOrder = (orders.data ?? []).find((order) => order.id === orderId);
  const selectedReturnOrder = (orders.data ?? []).find((order) => order.id === returnOrderId);
  const returnBins = bins.filter((bin) => bin.storeId === returnStoreId);
  const formBins = bins.filter((bin) => bin.storeId === storeId);

  const returnStock = useQuery({
    queryKey: ["inventory", "stock", "return", returnItemId, returnStoreId],
    enabled: canPost && canReadStock && Boolean(returnItemId && returnStoreId),
    queryFn: () =>
      unwrap<StockOnHandRow[]>(
        api.GET("/api/v1/inventory/stock", {
          params: { query: { itemId: returnItemId, storeId: returnStoreId, status: "unrestricted" } },
        }),
      ),
  });
  const returnBatchOptions = Array.from(
    new Map(
      (returnStock.data ?? [])
        .filter((row) => row.batchId && row.batchNo)
        .map((row) => [row.batchId as string, { id: row.batchId as string, label: `${row.batchNo} · on hand ${qty(row.quantity)}` }]),
    ).values(),
  );

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["procurement"] });
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  function selectOrder(id: string) {
    setOrderId(id);
    const order = (orders.data ?? []).find((entry) => entry.id === id);
    setLineDrafts(
      (order?.lines ?? [])
        .map((line) => {
          const remaining = Math.max(0, num(line.quantity) - num(line.receivedQuantity));
          return {
            orderLineId: line.id,
            itemCode: line.itemCode,
            itemName: line.itemName,
            uom: line.uom,
            remaining,
            quantity: remaining > 0 ? String(remaining) : "0",
            batchNo: "",
            expiryDate: "",
            qcHold: false,
          };
        })
        .filter((line) => line.remaining > 0),
    );
  }

  function updateDraft(orderLineId: string, patch: Partial<ReceiptLineDraft>) {
    setLineDrafts((current) => current.map((line) => (line.orderLineId === orderLineId ? { ...line, ...patch } : line)));
  }

  async function postReceipt() {
    if (!orderId || !storeId || !binId) {
      setError("Select a purchase order, store and bin.");
      return;
    }
    const lines = lineDrafts
      .map((line) => ({
        orderLineId: line.orderLineId,
        quantity: Number(line.quantity),
        batchNo: line.batchNo.trim(),
        expiryDate: line.expiryDate || null,
        qcHold: line.qcHold,
      }))
      .filter((line) => Number.isFinite(line.quantity) && line.quantity > 0);
    if (lines.length === 0) {
      setError("Enter a received quantity for at least one line.");
      return;
    }
    if (lines.some((line) => !line.batchNo)) {
      setError("Every received line needs a batch number.");
      return;
    }
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const receipt = await unwrap<GoodsReceiptResponse>(
        api.POST("/api/v1/procurement/goods-receipts", {
          body: { orderId, storeId, binId, notes: notes.trim() || null, lines },
        }),
      );
      const order = (orders.data ?? []).find((entry) => entry.id === orderId);
      setSuccess(
        `Goods receipt ${receipt.grnNo} posted for ${money(receipt.totalAmount)} - stock ledger updated, GL accrual Dr 1300 / Cr 2150 posted${order ? `, order ${order.poNo} now ${humanize(order.status === "confirmed" ? "partially received" : order.status)}` : ""}.`,
      );
      setOrderId("");
      setLineDrafts([]);
      setNotes("");
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  async function postReturn() {
    if (!returnOrderId || !returnItemId || !returnStoreId || !returnBinId) {
      setReturnError("Select the purchase order, item, store and bin.");
      return;
    }
    const parsedQuantity = Number(returnQuantity);
    if (!Number.isFinite(parsedQuantity) || parsedQuantity <= 0) {
      setReturnError("Return quantity must be greater than zero.");
      return;
    }
    if (!returnReason.trim()) {
      setReturnError("A reason is required to return goods to the vendor.");
      return;
    }
    setReturnBusy(true);
    setReturnError(null);
    setSuccess(null);
    try {
      const created = await unwrap<GoodsReturnResponse>(
        api.POST("/api/v1/procurement/goods-returns", {
          body: {
            orderId: returnOrderId,
            itemId: returnItemId,
            storeId: returnStoreId,
            binId: returnBinId,
            batchId: returnBatchKey || null,
            quantity: parsedQuantity,
            reason: returnReason.trim(),
          },
        }),
      );
      setSuccess(`Return to vendor ${created.returnNo} posted for ${money(created.totalAmount)} - stock removed and GL reversal posted.`);
      setReturnQuantity("1");
      setReturnReason("");
      setReturnBatchKey("");
      refresh();
    } catch (caught) {
      setReturnError(errorMessage(caught));
    } finally {
      setReturnBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Goods Receipts"
        subtitle="Receive against confirmed purchase orders with batch/expiry capture, QC hold, GL accrual and return-to-vendor"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      {canPost && (
        <Card title="Post goods receipt">
          <div className="grid gap-3 lg:grid-cols-[1.2fr_1fr_1fr]">
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Purchase order</span>
              <Select value={orderId} onChange={(event) => selectOrder(event.target.value)}>
                <option value="">Select confirmed PO…</option>
                {receivableOrders.map((order) => (
                  <option key={order.id} value={order.id}>
                    {order.poNo} · {order.vendorName} · {order.currency} {money(order.totalAmount)}
                  </option>
                ))}
              </Select>
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Store</span>
              <Select
                value={storeId}
                onChange={(event) => {
                  setStoreId(event.target.value);
                  setBinId("");
                }}
              >
                <option value="">Select store…</option>
                {stores.map((store) => (
                  <option key={store.id} value={store.id}>
                    {store.code} · {store.name}
                  </option>
                ))}
              </Select>
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Bin</span>
              <Select value={binId} onChange={(event) => setBinId(event.target.value)} disabled={!storeId}>
                <option value="">Select bin…</option>
                {formBins.map((bin) => (
                  <option key={bin.id} value={bin.id}>
                    {bin.code} · {bin.name}
                  </option>
                ))}
              </Select>
            </label>
          </div>

          {selectedOrder && (
            <div className="mt-4">
              <div className="mb-2 flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
                <span>
                  {selectedOrder.poNo} · {selectedOrder.vendorName} · status {humanize(selectedOrder.status)}
                </span>
                <span>Remaining quantities are prefilled - reduce for partial deliveries.</span>
              </div>
              {lineDrafts.length === 0 ? (
                <p className="rounded-xl border border-line bg-paper/60 p-3 text-sm text-muted">All lines on this order are already fully received.</p>
              ) : (
                <div className="space-y-2">
                  {lineDrafts.map((line, index) => (
                    <div key={line.orderLineId} className="grid gap-2 rounded-xl border border-line p-3 lg:grid-cols-[1.3fr_86px_1fr_150px_auto]">
                      <div>
                        <div className="font-mono text-xs text-muted">{line.itemCode}</div>
                        <div className="text-sm font-medium">{line.itemName}</div>
                        <div className="text-xs text-muted">
                          Remaining {qty(line.remaining)} {line.uom}
                        </div>
                      </div>
                      <label className="block text-xs">
                        <span className="mb-1 block text-muted">Receive qty</span>
                        <TextInput
                          type="number"
                          min="0"
                          max={line.remaining}
                          step="0.01"
                          value={line.quantity}
                          onChange={(event) => updateDraft(line.orderLineId, { quantity: event.target.value })}
                        />
                      </label>
                      <label className="block text-xs">
                        <span className="mb-1 block text-muted">Batch number</span>
                        <TextInput
                          value={line.batchNo}
                          onChange={(event) => updateDraft(line.orderLineId, { batchNo: event.target.value })}
                          placeholder={`e.g. B-${new Date().getFullYear()}-${String(index + 1).padStart(3, "0")}`}
                        />
                      </label>
                      <label className="block text-xs">
                        <span className="mb-1 block text-muted">Expiry date</span>
                        <TextInput type="date" value={line.expiryDate} onChange={(event) => updateDraft(line.orderLineId, { expiryDate: event.target.value })} />
                      </label>
                      <label className="flex items-end gap-1.5 pb-2 text-xs">
                        <input
                          type="checkbox"
                          checked={line.qcHold}
                          onChange={(event) => updateDraft(line.orderLineId, { qcHold: event.target.checked })}
                          className="h-4 w-4 rounded border-line accent-[var(--color-teal,#1a66d6)]"
                        />
                        QC hold
                      </label>
                    </div>
                  ))}
                  <div className="grid gap-3 sm:grid-cols-[1fr_auto]">
                    <label className="block text-sm">
                      <span className="mb-1 block text-ink-2">Notes</span>
                      <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Delivery note / vehicle reference" />
                    </label>
                    <div className="flex items-end">
                      <Button onClick={() => void postReceipt()} disabled={busy} className="w-full sm:w-auto">
                        {busy ? "Posting…" : "Post goods receipt"}
                      </Button>
                    </div>
                  </div>
                </div>
              )}
            </div>
          )}
          <p className="mt-3 text-xs text-muted">
            Each line creates an append-only stock ledger receipt (QC-hold lines land in qc_hold status), accrues GL Dr 1300 / Cr 2150, and
            re-evaluates blocked or held vendor invoices for this order automatically.
          </p>
        </Card>
      )}

      <Card title="Posted goods receipts">
        {receipts.isLoading && <LoadingText />}
        {receipts.isError && <ErrorText message={errorMessage(receipts.error)} />}
        {receipts.data && (
          <Table>
            <THead>
              <Th>GRN</Th>
              <Th>PO</Th>
              <Th>Store / Bin</Th>
              <Th>Received at</Th>
              <Th className="text-right">Total</Th>
              <Th>Lines</Th>
              <Th>Notes</Th>
              <Th />
            </THead>
            <TBody>
              {receipts.data.length === 0 && <EmptyRow colSpan={8} message="No goods receipts posted yet." />}
              {receipts.data.map((receipt) => (
                <Tr key={receipt.id}>
                  <Td className="font-mono text-xs font-semibold">{receipt.grnNo}</Td>
                  <Td className="font-mono text-xs">{receipt.orderNo}</Td>
                  <Td className="font-mono text-xs">
                    {storeMap.get(receipt.storeId)?.code ?? "?"} / {binMap.get(receipt.binId)?.code ?? "?"}
                  </Td>
                  <Td className="text-xs">{formatDateTime(receipt.receivedAt)}</Td>
                  <Td className="text-right font-mono font-semibold">{money(receipt.totalAmount)}</Td>
                  <Td>
                    <Badge>{receipt.lines.length} line(s)</Badge>
                  </Td>
                  <Td className="max-w-[200px] truncate text-xs text-muted">{receipt.notes ?? "-"}</Td>
                  <Td>
                    <Button size="sm" variant="secondary" onClick={() => setViewReceipt(receipt)}>
                      View
                    </Button>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      <div className="grid gap-5 xl:grid-cols-[1fr_380px]">
        <Card title="Returns to vendor">
          {returns.isLoading && <LoadingText />}
          {returns.isError && <ErrorText message={errorMessage(returns.error)} />}
          {returns.data && (
            <Table>
              <THead>
                <Th>Return</Th>
                <Th>PO</Th>
                <Th>Item</Th>
                <Th className="text-right">Qty</Th>
                <Th className="text-right">Total</Th>
                <Th>Reason</Th>
                <Th>Posting</Th>
                <Th>Date</Th>
              </THead>
              <TBody>
                {returns.data.length === 0 && <EmptyRow colSpan={8} message="No returns posted yet." />}
                {returns.data.map((entry) => (
                  <Tr key={entry.id}>
                    <Td className="font-mono text-xs font-semibold">{entry.returnNo}</Td>
                    <Td className="font-mono text-xs">{entry.orderNo}</Td>
                    <Td className="font-mono text-xs">{entry.itemCode}</Td>
                    <Td className="text-right font-mono">{qty(entry.quantity)}</Td>
                    <Td className="text-right font-mono">{money(entry.totalAmount)}</Td>
                    <Td className="max-w-[180px] truncate text-xs">{entry.reason}</Td>
                    <Td>
                      <Badge tone="good">Posted</Badge>
                    </Td>
                    <Td className="whitespace-nowrap text-xs text-muted">{formatDateTime(entry.createdAt)}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
        </Card>

        {canPost && (
          <Card title="Return goods to vendor">
            <div className="space-y-3">
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Purchase order</span>
                <Select
                  value={returnOrderId}
                  onChange={(event) => {
                    setReturnOrderId(event.target.value);
                    setReturnItemId("");
                    setReturnBatchKey("");
                  }}
                >
                  <option value="">Select PO with received goods…</option>
                  {returnableOrders.map((order) => (
                    <option key={order.id} value={order.id}>
                      {order.poNo} · {order.vendorName}
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Item</span>
                <Select
                  value={returnItemId}
                  onChange={(event) => {
                    setReturnItemId(event.target.value);
                    setReturnBatchKey("");
                  }}
                  disabled={!selectedReturnOrder}
                >
                  <option value="">Select received line…</option>
                  {(selectedReturnOrder?.lines ?? [])
                    .filter((line) => num(line.receivedQuantity) > 0)
                    .map((line) => (
                      <option key={line.id} value={line.itemId}>
                        {line.itemCode} · {line.itemName} (received {qty(line.receivedQuantity)})
                      </option>
                    ))}
                </Select>
              </label>
              <div className="grid grid-cols-2 gap-2">
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Store</span>
                  <Select
                    value={returnStoreId}
                    onChange={(event) => {
                      setReturnStoreId(event.target.value);
                      setReturnBinId("");
                      setReturnBatchKey("");
                    }}
                  >
                    <option value="">Select…</option>
                    {stores.map((store) => (
                      <option key={store.id} value={store.id}>
                        {store.code}
                      </option>
                    ))}
                  </Select>
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Bin</span>
                  <Select value={returnBinId} onChange={(event) => setReturnBinId(event.target.value)} disabled={!returnStoreId}>
                    <option value="">Select…</option>
                    {returnBins.map((bin) => (
                      <option key={bin.id} value={bin.id}>
                        {bin.code}
                      </option>
                    ))}
                  </Select>
                </label>
              </div>
              {canReadStock && returnBatchOptions.length > 0 && (
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Batch (optional)</span>
                  <Select value={returnBatchKey} onChange={(event) => setReturnBatchKey(event.target.value)}>
                    <option value="">FIFO - oldest unrestricted batch</option>
                    {returnBatchOptions.map((batch) => (
                      <option key={batch.id} value={batch.id}>
                        {batch.label}
                      </option>
                    ))}
                  </Select>
                </label>
              )}
              <div className="grid grid-cols-2 gap-2">
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Quantity</span>
                  <TextInput type="number" min="0.01" step="0.01" value={returnQuantity} onChange={(event) => setReturnQuantity(event.target.value)} />
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Reason</span>
                  <TextInput value={returnReason} onChange={(event) => setReturnReason(event.target.value)} placeholder="e.g. Damaged on arrival" />
                </label>
              </div>
              <ErrorText message={returnError} />
              <Button onClick={() => void postReturn()} disabled={returnBusy} className="w-full">
                {returnBusy ? "Posting…" : "Post return"}
              </Button>
              <p className="text-xs text-muted">Returns reduce received quantity and post the reversal Dr 2150 / Cr 1300 at the purchase order price.</p>
            </div>
          </Card>
        )}
      </div>

      <Modal open={viewReceipt !== null} title={`Goods receipt ${viewReceipt?.grnNo ?? ""}`} onClose={() => setViewReceipt(null)}>
        {viewReceipt && (
          <div className="space-y-3">
            <div className="flex flex-wrap items-center gap-2 text-xs text-muted">
              <Badge tone={statusTone(viewReceipt.status)}>{humanize(viewReceipt.status)}</Badge>
              <span>PO {viewReceipt.orderNo}</span>
              <span>· Store {storeMap.get(viewReceipt.storeId)?.code ?? "?"}</span>
              <span>· Bin {binMap.get(viewReceipt.binId)?.code ?? "?"}</span>
              <span>· {formatDateTime(viewReceipt.receivedAt)}</span>
            </div>
            <div className="overflow-x-auto rounded-xl border border-line">
              <table className="w-full text-left text-sm">
                <thead className="bg-paper/60 text-[11px] uppercase tracking-wide text-muted">
                  <tr>
                    <th className="px-3 py-2">Item</th>
                    <th className="px-3 py-2 text-right">Qty</th>
                    <th className="px-3 py-2">Batch</th>
                    <th className="px-3 py-2">Expiry</th>
                    <th className="px-3 py-2">QC</th>
                    <th className="px-3 py-2 text-right">Unit cost</th>
                    <th className="px-3 py-2 text-right">Line total</th>
                  </tr>
                </thead>
                <tbody>
                  {viewReceipt.lines.map((line) => (
                    <tr key={line.id} className="border-t border-line">
                      <td className="px-3 py-2">
                        <span className="font-mono text-xs text-muted">{line.itemCode}</span> {line.itemName}
                      </td>
                      <td className="px-3 py-2 text-right font-mono">{qty(line.quantity)}</td>
                      <td className="px-3 py-2 font-mono text-xs">{line.batchNo}</td>
                      <td className="px-3 py-2 text-xs">{line.expiryDate ? dateOnly(line.expiryDate) : "-"}</td>
                      <td className="px-3 py-2">{line.qcHold ? <Badge tone="warn">QC hold</Badge> : <Badge tone="good">Released</Badge>}</td>
                      <td className="px-3 py-2 text-right font-mono">{money(line.unitCost)}</td>
                      <td className="px-3 py-2 text-right font-mono font-semibold">{money(line.lineTotal)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="text-right text-sm font-semibold">Total {money(viewReceipt.totalAmount)}</div>
            {viewReceipt.notes && <p className="text-xs text-muted">Notes: {viewReceipt.notes}</p>}
          </div>
        )}
      </Modal>
    </div>
  );
}
