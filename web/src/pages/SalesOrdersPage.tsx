import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextArea, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type CustomerResponse,
  type ItemResponse,
  type QuotationResponse,
  type SalesOrderResponse,
} from "../lib/api/client";
import { hasAnyPermission, SALES_READ_PERMISSIONS } from "../lib/access";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { dateOnly, humanize, money, num, statusTone, todayIso } from "../lib/ops";

export function SalesOrdersPage() {
  const { hasPermission } = useAuth();
  if (!hasAnyPermission(hasPermission, SALES_READ_PERMISSIONS)) {
    return <NoAccess permission="sales.quotation.manage" />;
  }
  return <OrdersContent />;
}

function inDaysIso(days: number): string {
  const date = new Date();
  date.setDate(date.getDate() + days);
  return date.toISOString().slice(0, 10);
}

type DraftLine = { key: number; itemId: string; quantity: string; unitPrice: string };

function OrdersContent() {
  const { hasPermission } = useAuth();
  const canQuote = hasPermission("sales.quotation.manage");
  const canRelease = hasPermission("sales.credit.release");
  const canReadItems = hasPermission("inventory.stock.read") || hasPermission("inventory.master.manage");
  const queryClient = useQueryClient();
  const [statusFilter, setStatusFilter] = useState("");
  const [newOpen, setNewOpen] = useState(false);
  const [converting, setConverting] = useState<QuotationResponse | null>(null);
  const [releasing, setReleasing] = useState<SalesOrderResponse | null>(null);
  const [expandedOrderId, setExpandedOrderId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const quotations = useQuery({
    queryKey: ["sales", "quotations"],
    queryFn: () => unwrap<QuotationResponse[]>(api.GET("/api/v1/sales/quotations")),
    refetchInterval: 20_000,
  });
  const orders = useQuery({
    queryKey: ["sales", "orders", statusFilter],
    queryFn: () =>
      unwrap<SalesOrderResponse[]>(api.GET("/api/v1/sales/orders", { params: { query: statusFilter ? { status: statusFilter } : {} } })),
    refetchInterval: 20_000,
  });
  const customers = useQuery({
    queryKey: ["sales", "customers"],
    enabled: canQuote,
    queryFn: () => unwrap<CustomerResponse[]>(api.GET("/api/v1/sales/customers")),
  });
  const items = useQuery({
    queryKey: ["inventory", "items"],
    enabled: canQuote && canReadItems,
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });

  const quotationList = quotations.data ?? [];
  const orderList = orders.data ?? [];
  const creditHeld = orderList.filter((order) => order.status === "credit_hold").length;

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["sales"] });
    void queryClient.invalidateQueries({ queryKey: ["reporting"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Quotations & Orders"
        subtitle="Quotation to sales order conversion with advance/credit-limit control and finance credit release"
        actions={canQuote ? <Button onClick={() => setNewOpen(true)}>New quotation</Button> : undefined}
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="flex flex-wrap gap-2">
        <Badge>{quotationList.length} quotation{quotationList.length === 1 ? "" : "s"}</Badge>
        <Badge>{orderList.length} order{orderList.length === 1 ? "" : "s"}</Badge>
        <Badge tone={creditHeld > 0 ? "bad" : "good"}>{creditHeld} on credit hold</Badge>
      </div>

      <Card>
        <div className="mb-3">
          <h2 className="text-[15px] font-semibold text-ink">Quotations</h2>
          <p className="mt-0.5 text-xs text-muted">Draft quotations capture requested lines; blank unit prices resolve from the active customer price list</p>
        </div>
        {quotations.isLoading && <LoadingText />}
        {quotations.isError && <ErrorText message={errorMessage(quotations.error)} />}
        {quotations.data && (
          <Table>
            <THead>
              <Th>Quotation</Th>
              <Th>Customer</Th>
              <Th>Valid until</Th>
              <Th>Status</Th>
              <Th className="text-right">Subtotal</Th>
              <Th>Lines</Th>
              <Th>Converted order</Th>
              <Th />
            </THead>
            <TBody>
              {quotationList.length === 0 && <EmptyRow colSpan={8} message="No quotations yet." />}
              {quotationList.map((quotation) => (
                <Tr key={quotation.id}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{quotation.quotationNo}</Td>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{quotation.customerCode}</span> · {quotation.customerName}
                  </Td>
                  <Td className="whitespace-nowrap text-xs">{dateOnly(quotation.validUntil)}</Td>
                  <Td>
                    <Badge tone={statusTone(quotation.status)}>{humanize(quotation.status)}</Badge>
                  </Td>
                  <Td className="text-right text-xs font-semibold">{money(quotation.subtotal)}</Td>
                  <Td className="text-[11px] text-muted">
                    {quotation.lines.map((line) => (
                      <div key={line.id}>
                        {line.itemCode} × {num(line.quantity)} @ {money(line.unitPrice)}
                      </div>
                    ))}
                  </Td>
                  <Td className="font-mono text-[11px]">{quotation.convertedOrderNo ?? "—"}</Td>
                  <Td>
                    {canQuote && quotation.status === "draft" && (
                      <Button size="sm" variant="secondary" onClick={() => setConverting(quotation)}>
                        Convert to order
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
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Sales orders</h2>
            <p className="mt-0.5 text-xs text-muted">Orders exceeding credit limits or requiring advance payment are held until finance release</p>
          </div>
          <Select aria-label="Filter orders by status" value={statusFilter} onChange={(event) => setStatusFilter(event.target.value)} className="w-48">
            <option value="">All statuses</option>
            <option value="credit_hold">Credit hold</option>
            <option value="confirmed">Confirmed</option>
            <option value="partially_fulfilled">Partially fulfilled</option>
            <option value="fulfilled">Fulfilled</option>
            <option value="invoiced">Invoiced</option>
          </Select>
        </div>
        {orders.isLoading && <LoadingText />}
        {orders.isError && <ErrorText message={errorMessage(orders.error)} />}
        {orders.data && (
          <Table>
            <THead>
              <Th>Order</Th>
              <Th>Customer</Th>
              <Th>Order date</Th>
              <Th>Status</Th>
              <Th className="text-right">Subtotal</Th>
              <Th className="text-right">Advance</Th>
              <Th>Hold / release</Th>
              <Th />
            </THead>
            <TBody>
              {orderList.length === 0 && <EmptyRow colSpan={8} message="No sales orders yet." />}
              {orderList.map((order) => (
                <OrderRows
                  key={order.id}
                  order={order}
                  expanded={expandedOrderId === order.id}
                  canRelease={canRelease}
                  onToggle={() => setExpandedOrderId(expandedOrderId === order.id ? null : order.id)}
                  onRelease={() => setReleasing(order)}
                />
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {newOpen && (
        <NewQuotationModal
          customers={customers.data ?? []}
          items={items.data ?? []}
          onClose={() => setNewOpen(false)}
          onDone={(message) => {
            setNewOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {converting && (
        <ConvertQuotationModal
          quotation={converting}
          onClose={() => setConverting(null)}
          onDone={(message) => {
            setConverting(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {releasing && (
        <ReleaseCreditModal
          order={releasing}
          onClose={() => setReleasing(null)}
          onDone={(message) => {
            setReleasing(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function OrderRows({
  order,
  expanded,
  canRelease,
  onToggle,
  onRelease,
}: {
  order: SalesOrderResponse;
  expanded: boolean;
  canRelease: boolean;
  onToggle: () => void;
  onRelease: () => void;
}) {
  return (
    <>
      <Tr>
        <Td className="font-mono text-[11px] font-semibold text-ink">{order.orderNo}</Td>
        <Td className="text-xs">
          <span className="font-mono text-[11px] font-semibold text-ink">{order.customerCode}</span> · {order.customerName}
        </Td>
        <Td className="whitespace-nowrap text-xs">{dateOnly(order.orderDate)}</Td>
        <Td>
          <Badge tone={statusTone(order.status)}>{humanize(order.status)}</Badge>
        </Td>
        <Td className="text-right text-xs font-semibold">{money(order.subtotal)}</Td>
        <Td className="text-right text-xs">{money(order.advanceReceived)}</Td>
        <Td className="max-w-[220px] text-[11px]">
          {order.creditHoldReason && <div className="text-danger">{order.creditHoldReason}</div>}
          {order.releasedAt && (
            <div className="text-success">
              Released {formatDateTime(order.releasedAt)}
              {order.releaseNotes ? ` · ${order.releaseNotes}` : ""}
            </div>
          )}
          {!order.creditHoldReason && !order.releasedAt && <span className="text-muted">—</span>}
        </Td>
        <Td>
          <div className="flex flex-wrap gap-1.5">
            <Button size="sm" variant="secondary" onClick={onToggle}>
              {expanded ? "Hide lines" : "Lines"}
            </Button>
            {canRelease && order.status === "credit_hold" && (
              <Button size="sm" onClick={onRelease}>
                Release credit
              </Button>
            )}
          </div>
        </Td>
      </Tr>
      {expanded && (
        <tr className="border-t border-line bg-paper/40">
          <td colSpan={8} className="px-2 py-3">
            <Table>
              <THead>
                <Th>Item</Th>
                <Th className="text-right">Quantity</Th>
                <Th className="text-right">Unit price</Th>
                <Th className="text-right">Line total</Th>
                <Th className="text-right">Delivered</Th>
              </THead>
              <TBody>
                {order.lines.map((line) => (
                  <Tr key={line.id}>
                    <Td className="text-xs">
                      <span className="font-mono text-[11px] font-semibold text-ink">{line.itemCode}</span> · {line.itemName}
                    </Td>
                    <Td className="text-right text-xs">{num(line.quantity)}</Td>
                    <Td className="text-right text-xs">{money(line.unitPrice)}</Td>
                    <Td className="text-right text-xs">{money(line.lineTotal)}</Td>
                    <Td className="text-right text-xs">{num(line.deliveredQuantity)}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          </td>
        </tr>
      )}
    </>
  );
}

function NewQuotationModal({
  customers,
  items,
  onClose,
  onDone,
}: {
  customers: CustomerResponse[];
  items: ItemResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [customerId, setCustomerId] = useState(customers[0]?.id ?? "");
  const [validUntil, setValidUntil] = useState(inDaysIso(14));
  const [notes, setNotes] = useState("");
  const [lines, setLines] = useState<DraftLine[]>([{ key: 1, itemId: items[0]?.id ?? "", quantity: "1", unitPrice: "" }]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  function updateLine(key: number, patch: Partial<DraftLine>) {
    setLines((current) => current.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  }

  function addLine() {
    setLines((current) => [...current, { key: Date.now(), itemId: items[0]?.id ?? "", quantity: "1", unitPrice: "" }]);
  }

  function removeLine(key: number) {
    setLines((current) => (current.length === 1 ? current : current.filter((line) => line.key !== key)));
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!customerId) {
      setError("Select a customer.");
      return;
    }
    const payloadLines = lines
      .filter((line) => line.itemId && Number(line.quantity) > 0)
      .map((line) => ({
        itemId: line.itemId,
        quantity: Number(line.quantity),
        unitPrice: line.unitPrice.trim() === "" ? null : Number(line.unitPrice),
      }));
    if (payloadLines.length === 0) {
      setError("Add at least one line with an item and positive quantity.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<QuotationResponse>(
        api.POST("/api/v1/sales/quotations", {
          body: { customerId, validUntil, notes: notes.trim() || null, lines: payloadLines },
        }),
      );
      onDone(`Quotation ${created.quotationNo} created (${money(created.subtotal)}).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New quotation"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="new-quotation-form" disabled={busy}>
            {busy ? "Saving…" : "Create quotation"}
          </Button>
        </>
      }
    >
      <form id="new-quotation-form" className="space-y-3" onSubmit={submit}>
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Customer</span>
            <Select aria-label="Quotation customer" value={customerId} onChange={(event) => setCustomerId(event.target.value)}>
              {customers.length === 0 && <option value="">No customers</option>}
              {customers.map((customer) => (
                <option key={customer.id} value={customer.id}>
                  {customer.code} · {customer.name}
                </option>
              ))}
            </Select>
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Valid until</span>
            <TextInput type="date" value={validUntil} min={todayIso()} onChange={(event) => setValidUntil(event.target.value)} />
          </label>
        </div>
        <div className="space-y-2">
          {lines.map((line, index) => (
            <div key={line.key} className="grid grid-cols-[1fr_80px_110px_auto] items-end gap-2">
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Item {index + 1}</span>
                <Select aria-label={`Line ${index + 1} item`} value={line.itemId} onChange={(event) => updateLine(line.key, { itemId: event.target.value })}>
                  {items.length === 0 && <option value="">No items</option>}
                  {items.map((item) => (
                    <option key={item.id} value={item.id}>
                      {item.code} · {item.name}
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Qty</span>
                <TextInput
                  aria-label={`Line ${index + 1} quantity`}
                  type="number"
                  min="0.0001"
                  step="any"
                  value={line.quantity}
                  onChange={(event) => updateLine(line.key, { quantity: event.target.value })}
                />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Unit price</span>
                <TextInput
                  aria-label={`Line ${index + 1} unit price`}
                  type="number"
                  min="0"
                  step="0.01"
                  placeholder="Price list"
                  value={line.unitPrice}
                  onChange={(event) => updateLine(line.key, { unitPrice: event.target.value })}
                />
              </label>
              <Button variant="ghost" size="sm" onClick={() => removeLine(line.key)} disabled={lines.length === 1}>
                Remove
              </Button>
            </div>
          ))}
          <Button variant="secondary" size="sm" onClick={addLine}>
            Add line
          </Button>
        </div>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextArea rows={2} value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional quotation notes" />
        </label>
      </form>
      <ErrorText message={error} />
    </Modal>
  );
}

function ConvertQuotationModal({
  quotation,
  onClose,
  onDone,
}: {
  quotation: QuotationResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [advanceReceived, setAdvanceReceived] = useState("");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const order = await unwrap<SalesOrderResponse>(
        api.POST("/api/v1/sales/quotations/{id}/convert", {
          params: { path: { id: quotation.id } },
          body: { advanceReceived: advanceReceived.trim() === "" ? null : Number(advanceReceived), notes: notes.trim() || null },
        }),
      );
      const message =
        order.status === "credit_hold"
          ? `Order ${order.orderNo} created on credit hold: ${order.creditHoldReason ?? "requires finance release"}.`
          : `Order ${order.orderNo} confirmed.`;
      onDone(message);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Convert ${quotation.quotationNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Converting…" : "Convert to order"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {quotation.customerCode} · {quotation.customerName} · subtotal {money(quotation.subtotal)}
      </p>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Advance received (optional)</span>
        <TextInput type="number" min="0" step="0.01" value={advanceReceived} onChange={(event) => setAdvanceReceived(event.target.value)} placeholder="0.00" />
      </label>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Notes</span>
        <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional order notes" />
      </label>
      <p className="text-xs text-muted">Orders that exceed the credit limit, or require advance payment that is not yet received, are placed on credit hold.</p>
      <ErrorText message={error} />
    </Modal>
  );
}

function ReleaseCreditModal({
  order,
  onClose,
  onDone,
}: {
  order: SalesOrderResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [notes, setNotes] = useState("");
  const [advanceReceived, setAdvanceReceived] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!notes.trim()) {
      setError("Release justification notes are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const released = await unwrap<SalesOrderResponse>(
        api.POST("/api/v1/sales/orders/{id}/release-credit", {
          params: { path: { id: order.id } },
          body: { notes: notes.trim(), advanceReceived: advanceReceived.trim() === "" ? null : Number(advanceReceived) },
        }),
      );
      onDone(`Order ${released.orderNo} released and confirmed.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Release credit hold — ${order.orderNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Releasing…" : "Release order"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {order.customerCode} · {order.customerName} · {money(order.subtotal)}
      </p>
      {order.creditHoldReason && <p className="text-xs text-danger">Hold reason: {order.creditHoldReason}</p>}
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Release notes</span>
        <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Approved credit override justification" />
      </label>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Advance received (optional)</span>
        <TextInput type="number" min="0" step="0.01" value={advanceReceived} onChange={(event) => setAdvanceReceived(event.target.value)} placeholder="0.00" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}
