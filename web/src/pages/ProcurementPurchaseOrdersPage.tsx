import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CheckCircle2, Printer, XCircle } from "lucide-react";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, ProgressBar, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type GateCheckResponse,
  type LandedCostResponse,
  type PurchaseOrderResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, qty, statusTone } from "../lib/ops";
import { printPurchaseOrder } from "../lib/printPurchaseOrder";

export function ProcurementPurchaseOrdersPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("procurement.po.create") ||
    hasPermission("procurement.po.confirm") ||
    hasPermission("procurement.grn.post") ||
    hasPermission("procurement.invoice.capture") ||
    hasPermission("finance.gl.read");
  if (!allowed) {
    return <NoAccess permission="procurement.po.create" />;
  }
  return <PurchaseOrdersContent />;
}

function PurchaseOrdersContent() {
  const { hasPermission } = useAuth();
  const canCreate = hasPermission("procurement.po.create");
  const canConfirm = hasPermission("procurement.po.confirm");
  const queryClient = useQueryClient();
  const [viewTarget, setViewTarget] = useState<PurchaseOrderResponse | null>(null);
  const [gateTarget, setGateTarget] = useState<PurchaseOrderResponse | null>(null);
  const [landedTarget, setLandedTarget] = useState<PurchaseOrderResponse | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const orders = useQuery({
    queryKey: ["procurement", "purchase-orders"],
    queryFn: () => unwrap<PurchaseOrderResponse[]>(api.GET("/api/v1/procurement/purchase-orders")),
  });
  const landedCosts = useQuery({
    queryKey: ["procurement", "landed-costs"],
    queryFn: () => unwrap<LandedCostResponse[]>(api.GET("/api/v1/procurement/landed-costs")),
  });

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["procurement", "purchase-orders"] });
    void queryClient.invalidateQueries({ queryKey: ["procurement", "landed-costs"] });
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  async function runAction(order: PurchaseOrderResponse, action: "submit" | "cancel" | "close" | "confirm") {
    setBusyId(order.id);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<PurchaseOrderResponse>(
        action === "submit"
          ? api.POST("/api/v1/procurement/purchase-orders/{id}/submit", { params: { path: { id: order.id } } })
          : action === "cancel"
            ? api.POST("/api/v1/procurement/purchase-orders/{id}/cancel", { params: { path: { id: order.id } } })
            : action === "close"
              ? api.POST("/api/v1/procurement/purchase-orders/{id}/close", { params: { path: { id: order.id } } })
              : api.POST("/api/v1/procurement/purchase-orders/{id}/confirm", { params: { path: { id: order.id } } }),
      );
      setSuccess(`Purchase order ${updated.poNo} is now ${humanize(updated.status)}.`);
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Purchase Orders"
        subtitle="Approved requisitions converted to purchase orders with maker-checker, pre-audit gate checks, printable documents and landed costs"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        {orders.isLoading && <LoadingText />}
        {orders.isError && <ErrorText message={errorMessage(orders.error)} />}
        {orders.data && (
          <Table>
            <THead>
              <Th>PO</Th>
              <Th>Vendor</Th>
              <Th>Cost centre / Account</Th>
              <Th className="text-right">Total</Th>
              <Th>Received</Th>
              <Th>Status</Th>
              <Th />
            </THead>
            <TBody>
              {orders.data.length === 0 && <EmptyRow colSpan={7} message="No purchase orders yet - approve a requisition and convert it." />}
              {orders.data.map((order) => {
                const ordered = order.lines.reduce((sum, line) => sum + num(line.quantity), 0);
                const received = order.lines.reduce((sum, line) => sum + num(line.receivedQuantity), 0);
                const editable = order.status === "draft" || order.status === "rejected";
                const busy = busyId === order.id;
                return (
                  <Tr key={order.id}>
                    <Td>
                      <div className="font-mono text-xs font-semibold">{order.poNo}</div>
                      {order.prNo && <div className="text-[11px] text-muted">from {order.prNo}</div>}
                      <div className="text-[11px] text-muted">{formatDateTime(order.orderDate)}</div>
                    </Td>
                    <Td>
                      <div className="font-medium">{order.vendorName}</div>
                      <div className="font-mono text-xs text-muted">{order.vendorCode}</div>
                    </Td>
                    <Td className="font-mono text-xs">
                      <div>{order.costCentre}</div>
                      <div className="text-muted">
                        {order.accountCode} · {order.currency}
                        {order.incoterms ? ` · ${order.incoterms}` : ""}
                      </div>
                    </Td>
                    <Td className="text-right font-mono font-semibold">{money(order.totalAmount)}</Td>
                    <Td className="text-xs">
                      <span className="font-mono">
                        {qty(received)} / {qty(ordered)}
                      </span>
                      <ProgressBar value={ordered > 0 ? (received / ordered) * 100 : 0} className="mt-1 w-20" />
                    </Td>
                    <Td>
                      <Badge tone={statusTone(order.status)}>{humanize(order.status)}</Badge>
                      {order.workflowStatus && <div className="mt-1 text-[11px] text-muted">Workflow: {humanize(order.workflowStatus)}</div>}
                    </Td>
                    <Td>
                      <div className="flex flex-wrap gap-1.5">
                        <Button size="sm" variant="secondary" onClick={() => setViewTarget(order)}>
                          View
                        </Button>
                        <Button size="sm" variant="ghost" onClick={() => printPurchaseOrder(order)}>
                          <Printer size={13} aria-hidden="true" />
                          Print
                        </Button>
                        {canCreate && editable && (
                          <>
                            <Button size="sm" onClick={() => void runAction(order, "submit")} disabled={busy}>
                              {busy ? "…" : "Submit"}
                            </Button>
                            <Button size="sm" variant="ghost" onClick={() => void runAction(order, "cancel")} disabled={busy}>
                              Cancel
                            </Button>
                          </>
                        )}
                        {order.status === "approved" && (
                          <>
                            <Button size="sm" variant="secondary" onClick={() => setGateTarget(order)}>
                              Pre-audit
                            </Button>
                            {canConfirm && (
                              <Button size="sm" onClick={() => void runAction(order, "confirm")} disabled={busy}>
                                {busy ? "…" : "Confirm"}
                              </Button>
                            )}
                          </>
                        )}
                        {canCreate && (order.status === "confirmed" || order.status === "partially_received" || order.status === "received") && (
                          <>
                            <Button size="sm" variant="secondary" onClick={() => setLandedTarget(order)}>
                              Landed cost
                            </Button>
                            <Button size="sm" variant="ghost" onClick={() => void runAction(order, "close")} disabled={busy}>
                              Close
                            </Button>
                          </>
                        )}
                      </div>
                    </Td>
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
      </Card>

      <Card title="Landed costs">
        {landedCosts.isLoading && <LoadingText />}
        {landedCosts.isError && <ErrorText message={errorMessage(landedCosts.error)} />}
        {landedCosts.data && (
          <Table>
            <THead>
              <Th>Cost</Th>
              <Th>PO</Th>
              <Th>Description</Th>
              <Th>Method</Th>
              <Th className="text-right">Amount</Th>
              <Th>Applied to</Th>
            </THead>
            <TBody>
              {landedCosts.data.length === 0 && <EmptyRow colSpan={6} message="No landed costs posted yet." />}
              {landedCosts.data.map((cost) => (
                <Tr key={cost.id}>
                  <Td className="font-mono text-xs font-semibold">{cost.costNo}</Td>
                  <Td className="font-mono text-xs">{cost.orderNo}</Td>
                  <Td>{cost.description}</Td>
                  <Td>
                    <Badge>{humanize(cost.allocationMethod)}</Badge>
                  </Td>
                  <Td className="text-right font-mono font-semibold">{money(cost.amount)}</Td>
                  <Td className="text-xs">
                    {cost.allocations.map((allocation) => (
                      <div key={`${allocation.orderLineId}-${allocation.batchId ?? "none"}`}>
                        {allocation.itemCode}
                        {allocation.batchNo ? ` (${allocation.batchNo})` : ""}: <span className="font-mono">{money(allocation.allocatedAmount)}</span>
                      </div>
                    ))}
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
        <p className="mt-3 text-xs text-muted">
          Landed costs (freight, customs, insurance) are allocated across received lines by quantity or value and added to stock cost via
          value-adjustment ledger rows (Dr 1300 / Cr 2160).
        </p>
      </Card>

      <Modal open={viewTarget !== null} title={`Purchase order ${viewTarget?.poNo ?? ""}`} onClose={() => setViewTarget(null)}>
        {viewTarget && <PurchaseOrderDocument order={viewTarget} />}
      </Modal>

      {gateTarget && (
        <PreAuditModal
          orderId={gateTarget.id}
          poNo={gateTarget.poNo}
          onClose={() => setGateTarget(null)}
        />
      )}

      {landedTarget && (
        <LandedCostModal
          order={landedTarget}
          onClose={() => setLandedTarget(null)}
          onDone={(message) => {
            setLandedTarget(null);
            setSuccess(message);
            setError(null);
            refresh();
          }}
        />
      )}
    </div>
  );
}

function PurchaseOrderDocument({ order }: { order: PurchaseOrderResponse }) {
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <div className="text-lg font-semibold">{order.poNo}</div>
          <div className="mt-1 flex flex-wrap items-center gap-2 text-xs text-muted">
            <Badge tone={statusTone(order.status)}>{humanize(order.status)}</Badge>
            <span>Ordered {formatDateTime(order.orderDate)}</span>
            {order.expectedDate && <span>· Expected {order.expectedDate}</span>}
          </div>
        </div>
        <Button size="sm" variant="secondary" onClick={() => printPurchaseOrder(order)}>
          <Printer size={13} aria-hidden="true" />
          Print
        </Button>
      </div>
      <dl className="grid gap-2 rounded-xl border border-line bg-paper/60 p-3 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-xs text-muted">Vendor</dt>
          <dd className="font-medium">
            {order.vendorCode} · {order.vendorName}
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted">Cost centre / Account</dt>
          <dd className="font-mono text-xs">
            {order.costCentre} / {order.accountCode}
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted">Currency / Incoterms / LC</dt>
          <dd className="font-mono text-xs">
            {order.currency} {order.incoterms ? `· ${order.incoterms}` : ""} {order.lcReference ? `· ${order.lcReference}` : ""}
          </dd>
        </div>
        <div>
          <dt className="text-xs text-muted">Source requisition</dt>
          <dd className="font-mono text-xs">{order.prNo ?? "-"}</dd>
        </div>
      </dl>
      <div className="overflow-x-auto rounded-xl border border-line">
        <table className="w-full text-left text-sm">
          <thead className="bg-paper/60 text-[11px] uppercase tracking-wide text-muted">
            <tr>
              <th className="px-3 py-2">Item</th>
              <th className="px-3 py-2 text-right">Ordered</th>
              <th className="px-3 py-2 text-right">Received</th>
              <th className="px-3 py-2 text-right">Invoiced</th>
              <th className="px-3 py-2 text-right">Unit price</th>
              <th className="px-3 py-2 text-right">Line total</th>
            </tr>
          </thead>
          <tbody>
            {order.lines.map((line) => (
              <tr key={line.id} className="border-t border-line">
                <td className="px-3 py-2">
                  <span className="font-mono text-xs text-muted">{line.itemCode}</span> {line.itemName}
                </td>
                <td className="px-3 py-2 text-right font-mono">
                  {qty(line.quantity)} {line.uom}
                </td>
                <td className="px-3 py-2 text-right font-mono">{qty(line.receivedQuantity)}</td>
                <td className="px-3 py-2 text-right font-mono">{qty(line.invoicedQuantity)}</td>
                <td className="px-3 py-2 text-right font-mono">{money(line.unitPrice)}</td>
                <td className="px-3 py-2 text-right font-mono font-semibold">{money(line.lineTotal)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="flex justify-end text-sm font-semibold">Total {order.currency} {money(order.totalAmount)}</div>
      {order.notes && <p className="text-xs text-muted">Notes: {order.notes}</p>}
    </div>
  );
}

function PreAuditModal({ orderId, poNo, onClose }: { orderId: string; poNo: string; onClose: () => void }) {
  const checks = useQuery({
    queryKey: ["procurement", "pre-audit", orderId],
    queryFn: () => unwrap<GateCheckResponse[]>(api.GET("/api/v1/procurement/purchase-orders/{id}/pre-audit", { params: { path: { id: orderId } } })),
  });
  return (
    <Modal open title={`Pre-audit gate - ${poNo}`} onClose={onClose} footer={<Button variant="secondary" onClick={onClose}>Close</Button>}>
      <p className="text-sm text-ink-2">
        Confirmation is blocked unless vendor status, blacklist, available budget and the current fiscal period all pass.
      </p>
      {checks.isLoading && <LoadingText />}
      {checks.isError && <ErrorText message={errorMessage(checks.error)} />}
      {checks.data && (
        <div className="space-y-2">
          {checks.data.map((check) => (
            <div key={check.name} className={`flex items-start gap-2.5 rounded-xl border p-3 text-sm ${check.passed ? "border-line bg-paper/60" : "border-danger/30 bg-danger/5"}`}>
              {check.passed ? (
                <CheckCircle2 size={18} className="mt-0.5 shrink-0 text-success" aria-hidden="true" />
              ) : (
                <XCircle size={18} className="mt-0.5 shrink-0 text-danger" aria-hidden="true" />
              )}
              <div>
                <div className="font-medium">{humanize(check.name)}</div>
                <div className="text-xs text-muted">{check.message}</div>
              </div>
            </div>
          ))}
        </div>
      )}
    </Modal>
  );
}

function LandedCostModal({
  order,
  onClose,
  onDone,
}: {
  order: PurchaseOrderResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [description, setDescription] = useState("Freight and customs");
  const [amount, setAmount] = useState("");
  const [method, setMethod] = useState("quantity");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    const parsedAmount = Number(amount);
    if (!description.trim() || !Number.isFinite(parsedAmount) || parsedAmount <= 0) {
      setError("Description and a positive amount are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<LandedCostResponse>(
        api.POST("/api/v1/procurement/landed-costs", {
          body: { orderId: order.id, description: description.trim(), amount: parsedAmount, allocationMethod: method },
        }),
      );
      onDone(`Landed cost ${created.costNo} posted and allocated across ${created.allocations.length} received batch line(s).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Post landed cost - ${order.poNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Posting…" : "Post landed cost"}
          </Button>
        </>
      }
    >
      <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
        <div className="font-medium">
          {order.vendorName} · {order.poNo}
        </div>
        <div className="mt-1 text-xs text-muted">
          Order total {money(order.totalAmount)} · Received{" "}
          {qty(order.lines.reduce((sum, line) => sum + num(line.receivedQuantity), 0))} of {qty(order.lines.reduce((sum, line) => sum + num(line.quantity), 0))}
        </div>
      </div>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Description</span>
        <TextInput value={description} onChange={(event) => setDescription(event.target.value)} placeholder="e.g. Sea freight and customs" />
      </label>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Amount</span>
          <TextInput type="number" min="0.01" step="0.01" value={amount} onChange={(event) => setAmount(event.target.value)} placeholder="100.00" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Allocation method</span>
          <Select value={method} onChange={(event) => setMethod(event.target.value)}>
            <option value="quantity">By quantity</option>
            <option value="value">By value</option>
          </Select>
        </label>
      </div>
      <p className="text-xs text-muted">
        Allocated shares are rounded to cents with the residual on the last batch, added to stock value through 0-quantity ledger rows, and posted Dr
        1300 / Cr 2160.
      </p>
      <ErrorText message={error} />
    </Modal>
  );
}
