import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type PurchaseOrderResponse,
  type TaxRuleResponse,
  type VendorInvoiceResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { dateOnly, humanize, money, num, qty, statusTone, todayIso } from "../lib/ops";

type InvoiceLineDraft = {
  orderLineId: string;
  itemCode: string;
  itemName: string;
  uom: string;
  poQuantity: number;
  receivedQuantity: number;
  alreadyInvoiced: number;
  poUnitPrice: number;
  include: boolean;
  quantity: string;
  unitPrice: string;
};

export function ProcurementThreeWayMatchPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("procurement.invoice.capture") ||
    hasPermission("procurement.invoice.release") ||
    hasPermission("finance.payment.propose") ||
    hasPermission("finance.gl.read");
  if (!allowed) {
    return <NoAccess permission="procurement.invoice.capture" />;
  }
  return <ThreeWayMatchContent />;
}

function ThreeWayMatchContent() {
  const { hasPermission } = useAuth();
  const canCapture = hasPermission("procurement.invoice.capture");
  const canRelease = hasPermission("procurement.invoice.release");
  const queryClient = useQueryClient();
  const [releaseTarget, setReleaseTarget] = useState<VendorInvoiceResponse | null>(null);
  const [releaseReason, setReleaseReason] = useState("");
  const [releaseBusy, setReleaseBusy] = useState(false);
  const [releaseError, setReleaseError] = useState<string | null>(null);
  const [detailId, setDetailId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const invoices = useQuery({
    queryKey: ["procurement", "vendor-invoices"],
    queryFn: () => unwrap<VendorInvoiceResponse[]>(api.GET("/api/v1/procurement/vendor-invoices")),
  });
  const orders = useQuery({
    queryKey: ["procurement", "purchase-orders"],
    queryFn: () => unwrap<PurchaseOrderResponse[]>(api.GET("/api/v1/procurement/purchase-orders")),
  });
  const taxRules = useQuery({
    queryKey: ["finance", "tax-rules"],
    enabled: canCapture,
    queryFn: () => unwrap<TaxRuleResponse[]>(api.GET("/api/v1/finance/tax-rules")),
  });

  const rows = invoices.data ?? [];
  const holdCount = rows.filter((invoice) => invoice.status === "hold").length;
  const blockedCount = rows.filter((invoice) => invoice.status === "blocked").length;
  const released = rows.filter((invoice) => invoice.status === "released");
  const paid = rows.filter((invoice) => invoice.status === "paid");
  const defaultVat = num(taxRules.data?.find((rule) => rule.code === "VAT15")?.ratePercent) || 15;

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["procurement"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  async function submitRelease() {
    if (!releaseTarget) {
      return;
    }
    if (!releaseReason.trim()) {
      setReleaseError("A reason is required to release a held or blocked invoice.");
      return;
    }
    setReleaseBusy(true);
    setReleaseError(null);
    try {
      const releasedInvoice = await unwrap<VendorInvoiceResponse>(
        api.POST("/api/v1/procurement/vendor-invoices/{id}/release", {
          params: { path: { id: releaseTarget.id } },
          body: { reason: releaseReason.trim() },
        }),
      );
      setSuccess(`Invoice ${releasedInvoice.invoiceNo} released as override (${releasedInvoice.releaseReason}) and posted to the GL.`);
      setError(null);
      setReleaseTarget(null);
      setReleaseReason("");
      refresh();
    } catch (caught) {
      setReleaseError(errorMessage(caught));
    } finally {
      setReleaseBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Three-Way Match Workbench"
        subtitle="Capture vendor invoices, match PO ↔ goods receipt ↔ invoice within item tolerances, hold exceptions and release with a reason"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="On hold (variance)" value={holdCount} hint="Price or quantity outside tolerance" />
        <StatCard label="Blocked" value={blockedCount} hint="Waiting for a goods receipt" />
        <StatCard
          label="Released unpaid"
          value={money(released.reduce((sum, invoice) => sum + num(invoice.totalAmount), 0))}
          hint={`${released.length} invoice(s) posted to AP control`}
        />
        <StatCard label="Paid" value={money(paid.reduce((sum, invoice) => sum + num(invoice.totalAmount), 0))} hint={`${paid.length} invoice(s) settled`} />
      </div>

      {canCapture && (
        <CaptureInvoiceCard
          orders={orders.data ?? []}
          defaultVat={defaultVat}
          onDone={(message, isError) => {
            if (isError) {
              setError(message);
              setSuccess(null);
            } else {
              setSuccess(message);
              setError(null);
            }
            refresh();
          }}
        />
      )}

      <Card title="Captured vendor invoices">
        {invoices.isLoading && <LoadingText />}
        {invoices.isError && <ErrorText message={errorMessage(invoices.error)} />}
        {invoices.data && (
          <Table>
            <THead>
              <Th>Invoice</Th>
              <Th>Vendor / PO</Th>
              <Th className="text-right">Subtotal</Th>
              <Th className="text-right">Tax</Th>
              <Th className="text-right">Total</Th>
              <Th>Match</Th>
              <Th>Status</Th>
              <Th>Exception / note</Th>
              <Th>GL</Th>
              <Th />
            </THead>
            <TBody>
              {rows.length === 0 && <EmptyRow colSpan={10} message="No vendor invoices captured yet." />}
              {rows.map((invoice) => (
                <Tr key={invoice.id}>
                  <Td>
                    <div className="font-mono text-xs font-semibold">{invoice.invoiceNo}</div>
                    <div className="text-[11px] text-muted">{invoice.vendorInvoiceNo}</div>
                    <div className="text-[11px] text-muted">{formatDateTime(invoice.invoiceDate)}</div>
                  </Td>
                  <Td>
                    <div className="text-sm">{invoice.vendorName}</div>
                    <div className="font-mono text-[11px] text-muted">{invoice.orderNo}</div>
                  </Td>
                  <Td className="text-right font-mono">{money(invoice.subtotal)}</Td>
                  <Td className="text-right font-mono">{money(invoice.taxAmount)}</Td>
                  <Td className="text-right font-mono font-semibold">{money(invoice.totalAmount)}</Td>
                  <Td>
                    <Badge tone={statusTone(invoice.matchResult)}>{humanize(invoice.matchResult)}</Badge>
                    {num(invoice.varianceAmount) > 0 && <div className="mt-1 font-mono text-[11px] text-warn">Variance {money(invoice.varianceAmount)}</div>}
                  </Td>
                  <Td>
                    <Badge tone={statusTone(invoice.status)}>{humanize(invoice.status)}</Badge>
                    {invoice.paidAt && <div className="mt-1 text-[11px] text-muted">Paid {formatDateTime(invoice.paidAt)}</div>}
                  </Td>
                  <Td className="max-w-[220px] text-xs">
                    {invoice.holdReason && <div className="text-warn">{invoice.holdReason}</div>}
                    {invoice.releaseReason && <div className="text-muted">Release: {invoice.releaseReason}</div>}
                    {!invoice.holdReason && !invoice.releaseReason && <span className="text-muted">-</span>}
                  </Td>
                  <Td>
                    <Badge tone={invoice.glPosted ? "good" : "neutral"}>{invoice.glPosted ? "Posted" : "Not posted"}</Badge>
                  </Td>
                  <Td>
                    <div className="flex flex-wrap gap-1.5">
                      <Button size="sm" variant="secondary" onClick={() => setDetailId(invoice.id)}>
                        Match detail
                      </Button>
                      {canRelease && (invoice.status === "hold" || invoice.status === "blocked") && (
                        <Button
                          size="sm"
                          onClick={() => {
                            setReleaseTarget(invoice);
                            setReleaseReason("");
                            setReleaseError(null);
                          }}
                        >
                          Release
                        </Button>
                      )}
                    </div>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
        <p className="mt-3 text-xs text-muted">
          Tolerances come from the item master (price % and quantity %). Invoices are matched on cumulative invoiced quantity against posted goods
          receipts. Clean invoices post automatically; held invoices need a documented release reason (Dr 2150 + Dr 1400 tax / Cr 2100 AP).
        </p>
      </Card>

      <Modal
        open={releaseTarget !== null}
        title={`Release invoice${releaseTarget ? ` - ${releaseTarget.invoiceNo}` : ""}`}
        onClose={() => setReleaseTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setReleaseTarget(null)}>
              Cancel
            </Button>
            <Button onClick={() => void submitRelease()} disabled={releaseBusy}>
              {releaseBusy ? "Releasing…" : "Release & post to GL"}
            </Button>
          </>
        }
      >
        {releaseTarget && (
          <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
            <div className="font-medium">
              {releaseTarget.invoiceNo} · {releaseTarget.vendorName} · {money(releaseTarget.totalAmount)}
            </div>
            <div className="mt-1 text-xs text-muted">
              Match {humanize(releaseTarget.matchResult)} · {releaseTarget.holdReason ?? "No hold reason"}
            </div>
            {releaseTarget.matchResult === "missing_receipt" && (
              <div className="mt-2 rounded-lg border border-danger/25 bg-danger/5 p-2 text-xs text-danger">
                This invoice is blocked because no goods receipt exists yet. Post the receipt and it will be re-evaluated and released automatically.
              </div>
            )}
          </div>
        )}
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Override reason (required)</span>
          <TextInput value={releaseReason} onChange={(event) => setReleaseReason(event.target.value)} placeholder="e.g. Contract addendum approved by CFO" />
        </label>
        <p className="text-xs text-muted">Releasing an exception overrides the match result, marks the invoice as released and posts it to the GL.</p>
        <ErrorText message={releaseError} />
      </Modal>

      {detailId && <MatchDetailModal invoiceId={detailId} onClose={() => setDetailId(null)} />}
    </div>
  );
}

function CaptureInvoiceCard({
  orders,
  defaultVat,
  onDone,
}: {
  orders: PurchaseOrderResponse[];
  defaultVat: number;
  onDone: (message: string, isError: boolean) => void;
}) {
  const [orderId, setOrderId] = useState("");
  const [vendorInvoiceNo, setVendorInvoiceNo] = useState("");
  const [invoiceDate, setInvoiceDate] = useState(todayIso());
  const [dueDate, setDueDate] = useState(() => {
    const date = new Date();
    date.setDate(date.getDate() + 30);
    return date.toISOString().slice(0, 10);
  });
  const [taxAmount, setTaxAmount] = useState("");
  const [lineDrafts, setLineDrafts] = useState<InvoiceLineDraft[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const eligibleOrders = orders.filter((order) => order.status === "confirmed" || order.status === "partially_received" || order.status === "received");
  const subtotal = lineDrafts
    .filter((line) => line.include)
    .reduce((sum, line) => sum + (Number(line.quantity) || 0) * (Number(line.unitPrice) || 0), 0);
  const tax = Number(taxAmount) || 0;
  const total = subtotal + tax;

  function selectOrder(id: string) {
    setOrderId(id);
    const order = orders.find((entry) => entry.id === id);
    setLineDrafts(
      (order?.lines ?? []).map((line) => {
        const unbilled = Math.max(0, num(line.receivedQuantity) - num(line.invoicedQuantity));
        return {
          orderLineId: line.id,
          itemCode: line.itemCode,
          itemName: line.itemName,
          uom: line.uom,
          poQuantity: num(line.quantity),
          receivedQuantity: num(line.receivedQuantity),
          alreadyInvoiced: num(line.invoicedQuantity),
          poUnitPrice: num(line.unitPrice),
          include: unbilled > 0,
          quantity: unbilled > 0 ? String(unbilled) : "0",
          unitPrice: String(line.unitPrice),
        };
      }),
    );
    setTaxAmount("");
    setError(null);
  }

  function updateLine(orderLineId: string, patch: Partial<InvoiceLineDraft>) {
    setLineDrafts((current) => current.map((line) => (line.orderLineId === orderLineId ? { ...line, ...patch } : line)));
  }

  async function submit() {
    if (!orderId) {
      setError("Select a purchase order.");
      return;
    }
    if (!vendorInvoiceNo.trim()) {
      setError("Vendor invoice number is required.");
      return;
    }
    const included = lineDrafts.filter((line) => line.include);
    if (included.length === 0) {
      setError("Include at least one invoice line.");
      return;
    }
    const lines = included.map((line) => ({ orderLineId: line.orderLineId, quantity: Number(line.quantity), unitPrice: Number(line.unitPrice) }));
    if (lines.some((line) => !Number.isFinite(line.quantity) || line.quantity <= 0 || !Number.isFinite(line.unitPrice) || line.unitPrice < 0)) {
      setError("Included lines need a positive quantity and non-negative unit price.");
      return;
    }
    if (!Number.isFinite(tax) || tax < 0) {
      setError("Tax amount cannot be negative.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const invoice = await unwrap<VendorInvoiceResponse>(
        api.POST("/api/v1/procurement/vendor-invoices", {
          body: {
            orderId,
            vendorInvoiceNo: vendorInvoiceNo.trim(),
            invoiceDate: invoiceDate ? new Date(invoiceDate).toISOString() : null,
            dueDate: dueDate || null,
            taxAmount: tax,
            lines,
          },
        }),
      );
      if (invoice.status === "released") {
        onDone(`Invoice ${invoice.invoiceNo} matched clean (${humanize(invoice.matchResult)}) and was released automatically - GL posted.`, false);
      } else {
        onDone(`Invoice ${invoice.invoiceNo} is ${humanize(invoice.status)}: ${invoice.holdReason ?? humanize(invoice.matchResult)}`, false);
      }
      setVendorInvoiceNo("");
      setTaxAmount("");
      refreshOrderLines();
    } catch (caught) {
      const message = errorMessage(caught);
      setError(message);
      onDone(message, true);
    } finally {
      setBusy(false);
    }
  }

  function refreshOrderLines() {
    // Clear captured lines so the next invoice starts fresh; the parent invalidates PO invoiced quantities on refresh.
    setOrderId("");
    setLineDrafts([]);
  }

  function applyDefaultVat() {
    setTaxAmount((subtotal * defaultVat / 100).toFixed(2));
  }

  return (
    <Card title="Capture vendor invoice">
      <div className="grid gap-3 lg:grid-cols-4">
        <label className="block text-sm lg:col-span-2">
          <span className="mb-1 block text-ink-2">Purchase order</span>
          <Select value={orderId} onChange={(event) => selectOrder(event.target.value)}>
            <option value="">Select confirmed or received PO…</option>
            {eligibleOrders.map((order) => (
              <option key={order.id} value={order.id}>
                {order.poNo} · {order.vendorName} · {humanize(order.status)}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Vendor invoice number</span>
          <TextInput value={vendorInvoiceNo} onChange={(event) => setVendorInvoiceNo(event.target.value)} placeholder="e.g. VINV-2041" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Tax amount</span>
          <div className="flex gap-1.5">
            <TextInput type="number" min="0" step="0.01" value={taxAmount} onChange={(event) => setTaxAmount(event.target.value)} placeholder="0.00" />
            <Button size="sm" variant="secondary" onClick={applyDefaultVat} title={`Apply ${defaultVat}% VAT on ${money(subtotal)}`}>
              VAT {defaultVat}%
            </Button>
          </div>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Invoice date</span>
          <TextInput type="date" value={invoiceDate} onChange={(event) => setInvoiceDate(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Due date</span>
          <TextInput type="date" value={dueDate} onChange={(event) => setDueDate(event.target.value)} />
        </label>
        <div className="rounded-xl border border-line bg-paper/60 px-3 py-2 text-xs lg:col-span-2">
          <div className="flex justify-between">
            <span className="text-muted">Subtotal</span>
            <span className="font-mono font-semibold">{money(subtotal)}</span>
          </div>
          <div className="flex justify-between">
            <span className="text-muted">Tax</span>
            <span className="font-mono">{money(tax)}</span>
          </div>
          <div className="mt-1 flex justify-between border-t border-line pt-1 text-sm font-semibold">
            <span>Invoice total</span>
            <span className="font-mono">{money(total)}</span>
          </div>
        </div>
      </div>

      {lineDrafts.length > 0 && (
        <div className="mt-4 overflow-x-auto rounded-xl border border-line">
          <table className="w-full text-left text-sm">
            <thead className="bg-paper/60 text-[11px] uppercase tracking-wide text-muted">
              <tr>
                <th className="px-3 py-2">Include</th>
                <th className="px-3 py-2">Item</th>
                <th className="px-3 py-2 text-right">PO qty / price</th>
                <th className="px-3 py-2 text-right">Received</th>
                <th className="px-3 py-2 text-right">Invoiced</th>
                <th className="px-3 py-2">Invoice qty</th>
                <th className="px-3 py-2">Invoice unit price</th>
                <th className="px-3 py-2 text-right">Line total</th>
              </tr>
            </thead>
            <tbody>
              {lineDrafts.map((line) => (
                <tr key={line.orderLineId} className="border-t border-line">
                  <td className="px-3 py-2">
                    <input
                      type="checkbox"
                      checked={line.include}
                      aria-label={`Include ${line.itemCode}`}
                      onChange={(event) => updateLine(line.orderLineId, { include: event.target.checked })}
                    />
                  </td>
                  <td className="px-3 py-2">
                    <div className="font-mono text-xs text-muted">{line.itemCode}</div>
                    <div>{line.itemName}</div>
                  </td>
                  <td className="px-3 py-2 text-right font-mono text-xs">
                    {qty(line.poQuantity)} {line.uom}
                    <div className="text-muted">{money(line.poUnitPrice)}</div>
                  </td>
                  <td className="px-3 py-2 text-right font-mono">{qty(line.receivedQuantity)}</td>
                  <td className="px-3 py-2 text-right font-mono">{qty(line.alreadyInvoiced)}</td>
                  <td className="w-24 px-3 py-2">
                    <TextInput
                      type="number"
                      min="0"
                      step="0.01"
                      value={line.quantity}
                      disabled={!line.include}
                      aria-label={`Invoice quantity ${line.itemCode}`}
                      onChange={(event) => updateLine(line.orderLineId, { quantity: event.target.value })}
                    />
                  </td>
                  <td className="w-28 px-3 py-2">
                    <TextInput
                      type="number"
                      min="0"
                      step="0.01"
                      value={line.unitPrice}
                      disabled={!line.include}
                      aria-label={`Invoice price ${line.itemCode}`}
                      onChange={(event) => updateLine(line.orderLineId, { unitPrice: event.target.value })}
                    />
                  </td>
                  <td className="px-3 py-2 text-right font-mono">
                    {line.include ? money((Number(line.quantity) || 0) * (Number(line.unitPrice) || 0)) : "-"}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      <div className="mt-3 flex flex-wrap items-center gap-2">
        <Button onClick={() => void submit()} disabled={busy || !orderId}>
          {busy ? "Capturing…" : "Capture & run three-way match"}
        </Button>
        <span className="text-xs text-muted">Invoiced quantities include earlier invoices on the same order; price/quantity tolerances are enforced per item.</span>
      </div>
      <div className="mt-3">
        <ErrorText message={error} />
      </div>
    </Card>
  );
}

function MatchDetailModal({ invoiceId, onClose }: { invoiceId: string; onClose: () => void }) {
  const detail = useQuery({
    queryKey: ["procurement", "vendor-invoice", invoiceId],
    queryFn: () => unwrap<VendorInvoiceResponse>(api.GET("/api/v1/procurement/vendor-invoices/{id}", { params: { path: { id: invoiceId } } })),
  });

  return (
    <Modal open title={`Match detail - ${detail.data?.invoiceNo ?? "loading"}`} onClose={onClose} footer={<Button variant="secondary" onClick={onClose}>Close</Button>}>
      {detail.isLoading && <LoadingText />}
      {detail.isError && <ErrorText message={errorMessage(detail.error)} />}
      {detail.data && (
        <div className="space-y-3">
          <div className="flex flex-wrap items-center gap-2 text-xs text-muted">
            <Badge tone={statusTone(detail.data.status)}>{humanize(detail.data.status)}</Badge>
            <Badge tone={statusTone(detail.data.matchResult)}>{humanize(detail.data.matchResult)}</Badge>
            <span>
              {detail.data.vendorName} · {detail.data.vendorInvoiceNo} · PO {detail.data.orderNo}
            </span>
            <span>Due {detail.data.dueDate ? dateOnly(detail.data.dueDate) : "-"}</span>
          </div>
          {(detail.data.holdReason || detail.data.releaseReason) && (
            <div className="rounded-xl border border-line bg-paper/60 p-3 text-xs">
              {detail.data.holdReason && <div className="text-warn">Hold: {detail.data.holdReason}</div>}
              {detail.data.releaseReason && <div className="mt-1">Release: {detail.data.releaseReason}</div>}
            </div>
          )}
          <Table>
            <THead>
              <Th>Item</Th>
              <Th className="text-right">PO qty</Th>
              <Th className="text-right">PO price</Th>
              <Th className="text-right">Received</Th>
              <Th className="text-right">Invoiced</Th>
              <Th className="text-right">Inv price</Th>
              <Th className="text-right">Tolerance</Th>
              <Th className="text-right">Variance</Th>
              <Th>Line status</Th>
            </THead>
            <TBody>
              {(detail.data.matchLines ?? []).map((line) => (
                <Tr key={`${line.orderLineId}-${line.invoiceUnitPrice}`}>
                  <Td>
                    <div className="font-mono text-xs text-muted">{line.itemCode}</div>
                    <div className="text-xs">{line.itemName}</div>
                  </Td>
                  <Td className="text-right font-mono">{qty(line.poQuantity)}</Td>
                  <Td className="text-right font-mono">{money(line.poUnitPrice)}</Td>
                  <Td className="text-right font-mono">{qty(line.receivedQuantity)}</Td>
                  <Td className="text-right font-mono">{qty(line.invoicedQuantity)}</Td>
                  <Td className="text-right font-mono">{money(line.invoiceUnitPrice)}</Td>
                  <Td className="text-right font-mono text-xs">
                    ±{line.priceTolerancePercent}% / ±{line.quantityTolerancePercent}%
                  </Td>
                  <Td className="text-right font-mono">{num(line.priceVariance) > 0 ? money(line.priceVariance) : "-"}</Td>
                  <Td>
                    <Badge tone={line.status === "ok" ? "good" : line.status === "missing_receipt" ? "bad" : "warn"}>{humanize(line.status)}</Badge>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
          <div className="flex flex-wrap justify-between gap-2 text-sm">
            <span className="text-muted">
              Subtotal {money(detail.data.subtotal)} · Tax {money(detail.data.taxAmount)} · Total <strong>{money(detail.data.totalAmount)}</strong>
            </span>
            <span className={detail.data.glPosted ? "text-success" : "text-muted"}>{detail.data.glPosted ? "GL posted" : "Not posted to GL"}</span>
          </div>
        </div>
      )}
    </Modal>
  );
}
