import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type DeliveryNoteResponse,
  type SalesInvoiceResponse,
  type SalesOrderResponse,
  type WarehouseNode,
} from "../lib/api/client";
import { hasAnyPermission, SALES_READ_PERMISSIONS } from "../lib/access";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { flattenLocations } from "../lib/inventory";
import { dateOnly, humanize, money, num, statusTone } from "../lib/ops";

export function SalesFulfilmentPage() {
  const { hasPermission } = useAuth();
  if (!hasAnyPermission(hasPermission, SALES_READ_PERMISSIONS)) {
    return <NoAccess permission="sales.delivery.manage" />;
  }
  return <FulfilmentContent />;
}

function FulfilmentContent() {
  const { hasPermission } = useAuth();
  const canDeliver = hasPermission("sales.delivery.manage") || hasPermission("sales.order.manage");
  const canInvoice = hasPermission("sales.invoice.manage");
  const canReadLocations = hasPermission("inventory.stock.read") || hasPermission("inventory.master.manage");
  const queryClient = useQueryClient();
  const [deliveryOpen, setDeliveryOpen] = useState(false);
  const [invoiceOpen, setInvoiceOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const deliveries = useQuery({
    queryKey: ["sales", "deliveries"],
    queryFn: () => unwrap<DeliveryNoteResponse[]>(api.GET("/api/v1/sales/deliveries")),
    refetchInterval: 20_000,
  });
  const invoices = useQuery({
    queryKey: ["sales", "invoices"],
    queryFn: () => unwrap<SalesInvoiceResponse[]>(api.GET("/api/v1/sales/invoices")),
    refetchInterval: 20_000,
  });
  const orders = useQuery({
    queryKey: ["sales", "orders", "dispatchable"],
    enabled: canDeliver,
    queryFn: () => unwrap<SalesOrderResponse[]>(api.GET("/api/v1/sales/orders")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    enabled: canDeliver && canReadLocations,
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });

  const deliveryList = deliveries.data ?? [];
  const invoiceList = invoices.data ?? [];
  const dispatchableOrders = (orders.data ?? []).filter((order) => order.status === "confirmed" || order.status === "partially_fulfilled");
  const invoiceableDeliveries = deliveryList.filter((delivery) => !delivery.invoiceId);
  const { stores } = flattenLocations(locations.data);
  const openAr = invoiceList.reduce((total, invoice) => total + num(invoice.outstandingAmount), 0);

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["sales"] });
    void queryClient.invalidateQueries({ queryKey: ["reporting"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Deliveries & Invoices"
        subtitle="FIFO stock dispatch to delivery notes, then sales invoicing with VAT and withholding tax posting"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="flex flex-wrap gap-2">
        <Badge>{deliveryList.length} delivery note{deliveryList.length === 1 ? "" : "s"}</Badge>
        <Badge>{invoiceList.length} invoice{invoiceList.length === 1 ? "" : "s"}</Badge>
        <Badge tone={openAr > 0 ? "warn" : "good"}>AR outstanding {money(openAr)}</Badge>
      </div>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Delivery notes</h2>
            <p className="mt-0.5 text-xs text-muted">Dispatch issues stock FIFO from the selected store and posts cost of goods sold</p>
          </div>
          {canDeliver && <Button onClick={() => setDeliveryOpen(true)}>New delivery</Button>}
        </div>
        {deliveries.isLoading && <LoadingText />}
        {deliveries.isError && <ErrorText message={errorMessage(deliveries.error)} />}
        {deliveries.data && (
          <Table>
            <THead>
              <Th>Delivery</Th>
              <Th>Order</Th>
              <Th>Customer</Th>
              <Th>Store</Th>
              <Th>Status</Th>
              <Th>Dispatched</Th>
              <Th>Carrier / tracking</Th>
              <Th className="text-right">Cost</Th>
              <Th>Invoice</Th>
            </THead>
            <TBody>
              {deliveryList.length === 0 && <EmptyRow colSpan={9} message="No deliveries dispatched yet." />}
              {deliveryList.map((delivery) => (
                <Tr key={delivery.id}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{delivery.deliveryNo}</Td>
                  <Td className="font-mono text-[11px]">{delivery.orderNo}</Td>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{delivery.customerCode}</span> · {delivery.customerName}
                  </Td>
                  <Td className="font-mono text-[11px]">{delivery.storeCode}</Td>
                  <Td>
                    <Badge tone={statusTone(delivery.status)}>{humanize(delivery.status)}</Badge>
                  </Td>
                  <Td className="whitespace-nowrap text-xs">{formatDateTime(delivery.dispatchedAt)}</Td>
                  <Td className="text-[11px] text-muted">
                    <div>{delivery.carrier ?? "—"}</div>
                    {delivery.trackingNo && <div className="font-mono">{delivery.trackingNo}</div>}
                  </Td>
                  <Td className="text-right text-xs">{money(delivery.totalCost)}</Td>
                  <Td className="text-[11px]">
                    {delivery.invoiceNo ? (
                      <span className="font-mono font-semibold text-ink">{delivery.invoiceNo}</span>
                    ) : (
                      <Badge tone="warn">Not invoiced</Badge>
                    )}
                    <div className="mt-1 text-muted">
                      {delivery.lines.map((line) => (
                        <div key={line.id}>
                          {line.itemCode} × {num(line.quantity)}
                          {line.batchNos ? ` · ${line.batchNos}` : ""}
                        </div>
                      ))}
                    </div>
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
            <h2 className="text-[15px] font-semibold text-ink">Sales invoices</h2>
            <p className="mt-0.5 text-xs text-muted">VAT 15% and WHT 1% default from finance tax rules; net receivable posts to AR</p>
          </div>
          {canInvoice && <Button onClick={() => setInvoiceOpen(true)}>New invoice</Button>}
        </div>
        {invoices.isLoading && <LoadingText />}
        {invoices.isError && <ErrorText message={errorMessage(invoices.error)} />}
        {invoices.data && (
          <Table>
            <THead>
              <Th>Invoice</Th>
              <Th>Order / delivery</Th>
              <Th>Customer</Th>
              <Th>Date</Th>
              <Th>Due</Th>
              <Th>Status</Th>
              <Th className="text-right">Subtotal</Th>
              <Th className="text-right">VAT</Th>
              <Th className="text-right">WHT</Th>
              <Th className="text-right">Total</Th>
              <Th className="text-right">Outstanding</Th>
            </THead>
            <TBody>
              {invoiceList.length === 0 && <EmptyRow colSpan={11} message="No sales invoices issued yet." />}
              {invoiceList.map((invoice) => (
                <Tr key={invoice.id}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{invoice.invoiceNo}</Td>
                  <Td className="text-[11px] text-muted">
                    <div className="font-mono text-ink">{invoice.orderNo}</div>
                    <div className="font-mono">{invoice.deliveryNo}</div>
                  </Td>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{invoice.customerCode}</span> · {invoice.customerName}
                  </Td>
                  <Td className="whitespace-nowrap text-xs">{dateOnly(invoice.invoiceDate)}</Td>
                  <Td className="whitespace-nowrap text-xs">{dateOnly(invoice.dueDate)}</Td>
                  <Td>
                    <Badge tone={statusTone(invoice.status)}>{humanize(invoice.status)}</Badge>
                  </Td>
                  <Td className="text-right text-xs">{money(invoice.subtotal)}</Td>
                  <Td className="text-right text-xs">
                    {money(invoice.salesTaxAmount)}
                    <div className="text-[10px] text-muted">{num(invoice.salesTaxPercent)}%</div>
                  </Td>
                  <Td className="text-right text-xs">
                    {money(invoice.whtAmount)}
                    <div className="text-[10px] text-muted">{num(invoice.whtPercent)}%</div>
                  </Td>
                  <Td className="text-right text-xs font-semibold">{money(invoice.totalAmount)}</Td>
                  <Td className="text-right text-xs">{money(invoice.outstandingAmount)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {deliveryOpen && (
        <NewDeliveryModal
          orders={dispatchableOrders}
          stores={stores}
          onClose={() => setDeliveryOpen(false)}
          onDone={(message) => {
            setDeliveryOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {invoiceOpen && (
        <NewInvoiceModal
          deliveries={invoiceableDeliveries}
          onClose={() => setInvoiceOpen(false)}
          onDone={(message) => {
            setInvoiceOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function NewDeliveryModal({
  orders,
  stores,
  onClose,
  onDone,
}: {
  orders: SalesOrderResponse[];
  stores: { id: string; code: string; name: string }[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [salesOrderId, setSalesOrderId] = useState(orders[0]?.id ?? "");
  const [storeId, setStoreId] = useState(stores.find((store) => store.code === "ST-CENTRAL")?.id ?? stores[0]?.id ?? "");
  const [carrier, setCarrier] = useState("");
  const [trackingNo, setTrackingNo] = useState("");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!salesOrderId || !storeId) {
      setError("Select a confirmed sales order and a dispatch store.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<DeliveryNoteResponse>(
        api.POST("/api/v1/sales/deliveries", {
          body: {
            salesOrderId,
            storeId,
            carrier: carrier.trim() || null,
            trackingNo: trackingNo.trim() || null,
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(`Delivery ${created.deliveryNo} dispatched from ${created.storeCode} (cost ${money(created.totalCost)}).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New delivery note"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Dispatching…" : "Dispatch delivery"}
          </Button>
        </>
      }
    >
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Sales order</span>
        <Select aria-label="Sales order" value={salesOrderId} onChange={(event) => setSalesOrderId(event.target.value)}>
          {orders.length === 0 && <option value="">No confirmed orders awaiting dispatch</option>}
          {orders.map((order) => (
            <option key={order.id} value={order.id}>
              {order.orderNo} · {order.customerCode} · {money(order.subtotal)}
            </option>
          ))}
        </Select>
      </label>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Dispatch store</span>
        <Select aria-label="Store" value={storeId} onChange={(event) => setStoreId(event.target.value)}>
          {stores.length === 0 && <option value="">No stores available</option>}
          {stores.map((store) => (
            <option key={store.id} value={store.id}>
              {store.code} · {store.name}
            </option>
          ))}
        </Select>
      </label>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Carrier</span>
          <TextInput value={carrier} onChange={(event) => setCarrier(event.target.value)} placeholder="Logistics provider" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Tracking no</span>
          <TextInput value={trackingNo} onChange={(event) => setTrackingNo(event.target.value)} placeholder="TRK-…" />
        </label>
      </div>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Notes</span>
        <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional dispatch notes" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}

function NewInvoiceModal({
  deliveries,
  onClose,
  onDone,
}: {
  deliveries: DeliveryNoteResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [deliveryNoteId, setDeliveryNoteId] = useState(deliveries[0]?.id ?? "");
  const [salesTaxPercent, setSalesTaxPercent] = useState("");
  const [whtPercent, setWhtPercent] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!deliveryNoteId) {
      setError("Select a dispatched delivery to invoice.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<SalesInvoiceResponse>(
        api.POST("/api/v1/sales/invoices", {
          body: {
            deliveryNoteId,
            salesTaxPercent: salesTaxPercent.trim() === "" ? null : Number(salesTaxPercent),
            whtPercent: whtPercent.trim() === "" ? null : Number(whtPercent),
          },
        }),
      );
      onDone(`Invoice ${created.invoiceNo} posted for ${money(created.totalAmount)} (VAT ${money(created.salesTaxAmount)}, WHT ${money(created.whtAmount)}).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New sales invoice"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Posting…" : "Post invoice"}
          </Button>
        </>
      }
    >
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Delivery note</span>
        <Select aria-label="Delivery note" value={deliveryNoteId} onChange={(event) => setDeliveryNoteId(event.target.value)}>
          {deliveries.length === 0 && <option value="">No uninvoiced deliveries</option>}
          {deliveries.map((delivery) => (
            <option key={delivery.id} value={delivery.id}>
              {delivery.deliveryNo} · {delivery.customerCode} · {delivery.orderNo}
            </option>
          ))}
        </Select>
      </label>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Sales tax % (default 15)</span>
          <TextInput type="number" min="0" max="100" step="0.01" value={salesTaxPercent} onChange={(event) => setSalesTaxPercent(event.target.value)} placeholder="15" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">WHT % (default 1)</span>
          <TextInput type="number" min="0" max="100" step="0.01" value={whtPercent} onChange={(event) => setWhtPercent(event.target.value)} placeholder="1" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}
