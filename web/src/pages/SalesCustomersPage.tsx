import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type CustomerExposureResponse,
  type CustomerResponse,
  type CustomerStatementResponse,
  type ItemResponse,
  type PriceListResponse,
} from "../lib/api/client";
import { hasAnyPermission, SALES_READ_PERMISSIONS } from "../lib/access";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { dateOnly, humanize, money, num, statusTone, todayIso } from "../lib/ops";

export function SalesCustomersPage() {
  const { hasPermission } = useAuth();
  if (!hasAnyPermission(hasPermission, SALES_READ_PERMISSIONS)) {
    return <NoAccess permission="sales.customer.manage" />;
  }
  return <CustomersContent />;
}

function nextYearIso(): string {
  const now = new Date();
  return `${now.getFullYear() + 1}-12-31`;
}

function CustomersContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("sales.customer.manage");
  const canReadItems = hasPermission("inventory.stock.read") || hasPermission("inventory.master.manage");
  const queryClient = useQueryClient();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [filterCustomerId, setFilterCustomerId] = useState("");
  const [newOpen, setNewOpen] = useState(false);
  const [priceOpen, setPriceOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const customers = useQuery({
    queryKey: ["sales", "customers"],
    queryFn: () => unwrap<CustomerResponse[]>(api.GET("/api/v1/sales/customers")),
  });
  const priceLists = useQuery({
    queryKey: ["sales", "price-lists", filterCustomerId],
    queryFn: () =>
      unwrap<PriceListResponse[]>(
        api.GET("/api/v1/sales/price-lists", { params: { query: filterCustomerId ? { customerId: filterCustomerId } : {} } }),
      ),
  });
  const items = useQuery({
    queryKey: ["inventory", "items"],
    enabled: canManage && canReadItems,
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const exposure = useQuery({
    queryKey: ["sales", "exposure", selectedId],
    enabled: selectedId !== null,
    queryFn: () => unwrap<CustomerExposureResponse>(api.GET("/api/v1/sales/customers/{customerId}/exposure", { params: { path: { customerId: selectedId ?? "" } } })),
  });
  const statement = useQuery({
    queryKey: ["sales", "statement", selectedId],
    enabled: selectedId !== null,
    queryFn: () =>
      unwrap<CustomerStatementResponse>(api.GET("/api/v1/sales/customers/{customerId}/statement", { params: { path: { customerId: selectedId ?? "" } } })),
  });

  const list = customers.data ?? [];
  const prices = priceLists.data ?? [];
  const itemList = items.data ?? [];

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["sales"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Customers & Price Lists"
        subtitle="Customer master with credit limits and payment terms, active price lists and credit exposure statements"
        actions={canManage ? <Button onClick={() => setNewOpen(true)}>New customer</Button> : undefined}
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Customers</h2>
            <p className="mt-0.5 text-xs text-muted">Select a customer to inspect exposure, open orders and account statement</p>
          </div>
          <Badge>{list.length} customers</Badge>
        </div>
        {customers.isLoading && <LoadingText />}
        {customers.isError && <ErrorText message={errorMessage(customers.error)} />}
        {customers.data && (
          <Table>
            <THead>
              <Th>Code</Th>
              <Th>Name</Th>
              <Th>Contact</Th>
              <Th>Email / phone</Th>
              <Th className="text-right">Credit limit</Th>
              <Th className="text-right">Terms</Th>
              <Th>Status</Th>
              <Th />
            </THead>
            <TBody>
              {list.length === 0 && <EmptyRow colSpan={8} message="No customers defined." />}
              {list.map((customer) => (
                <Tr key={customer.id}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{customer.code}</Td>
                  <Td className="text-xs font-medium text-ink">{customer.name}</Td>
                  <Td className="text-xs">{customer.contactName ?? "—"}</Td>
                  <Td className="text-xs text-muted">
                    <div>{customer.email ?? "—"}</div>
                    <div>{customer.phone ?? ""}</div>
                  </Td>
                  <Td className="text-right text-xs">{money(customer.creditLimit)}</Td>
                  <Td className="text-right text-xs">{num(customer.paymentTermsDays) === 0 ? "Advance" : `${customer.paymentTermsDays} days`}</Td>
                  <Td>
                    <Badge tone={customer.isActive ? "good" : "neutral"}>{customer.isActive ? "Active" : "Inactive"}</Badge>
                  </Td>
                  <Td>
                    <Button size="sm" variant="secondary" onClick={() => setSelectedId(selectedId === customer.id ? null : customer.id)}>
                      {selectedId === customer.id ? "Hide" : "Exposure"}
                    </Button>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {selectedId && (
        <Card>
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Exposure & statement — {exposure.data?.name ?? "…"}</h2>
              <p className="mt-0.5 text-xs text-muted">Open orders plus outstanding invoices compared against the approved credit limit</p>
            </div>
            {exposure.data && (
              <Badge tone={num(exposure.data.availableCredit) < 0 ? "bad" : "good"}>
                Available {money(exposure.data.availableCredit)}
              </Badge>
            )}
          </div>
          {exposure.isLoading && <LoadingText />}
          {exposure.isError && <ErrorText message={errorMessage(exposure.error)} />}
          {exposure.data && (
            <>
              <div className="mb-4 grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
                <StatCard label="Credit limit" value={money(exposure.data.creditLimit)} hint={`${exposure.data.paymentTermsDays} day terms`} />
                <StatCard label="Open orders" value={money(exposure.data.openOrderTotal)} hint={`${exposure.data.orders.length} active order(s)`} />
                <StatCard label="Outstanding invoices" value={money(exposure.data.outstandingInvoices)} hint={`${exposure.data.invoices.length} open invoice(s)`} />
                <StatCard
                  label="Total exposure"
                  value={money(exposure.data.exposure)}
                  hint={`Available ${money(exposure.data.availableCredit)}`}
                  hintTone={num(exposure.data.availableCredit) < 0 ? "bad" : "good"}
                />
              </div>
              <div className="grid gap-5 xl:grid-cols-2">
                <div>
                  <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">Open orders</div>
                  <Table>
                    <THead>
                      <Th>Order</Th>
                      <Th>Date</Th>
                      <Th>Status</Th>
                      <Th className="text-right">Subtotal</Th>
                    </THead>
                    <TBody>
                      {exposure.data.orders.length === 0 && <EmptyRow colSpan={4} message="No open orders." />}
                      {exposure.data.orders.map((order) => (
                        <Tr key={order.id}>
                          <Td className="font-mono text-[11px] font-semibold text-ink">{order.orderNo}</Td>
                          <Td className="text-xs">{dateOnly(order.orderDate)}</Td>
                          <Td>
                            <Badge tone={statusTone(order.status)}>{humanize(order.status)}</Badge>
                          </Td>
                          <Td className="text-right text-xs">{money(order.subtotal)}</Td>
                        </Tr>
                      ))}
                    </TBody>
                  </Table>
                </div>
                <div>
                  <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">Outstanding invoices</div>
                  <Table>
                    <THead>
                      <Th>Invoice</Th>
                      <Th>Due</Th>
                      <Th>Status</Th>
                      <Th className="text-right">Outstanding</Th>
                    </THead>
                    <TBody>
                      {exposure.data.invoices.length === 0 && <EmptyRow colSpan={4} message="No outstanding invoices." />}
                      {exposure.data.invoices.map((invoice) => (
                        <Tr key={invoice.id}>
                          <Td className="font-mono text-[11px] font-semibold text-ink">{invoice.invoiceNo}</Td>
                          <Td className="text-xs">{dateOnly(invoice.dueDate)}</Td>
                          <Td>
                            <Badge tone={statusTone(invoice.status)}>{humanize(invoice.status)}</Badge>
                          </Td>
                          <Td className="text-right text-xs">{money(invoice.outstandingAmount)}</Td>
                        </Tr>
                      ))}
                    </TBody>
                  </Table>
                </div>
              </div>
            </>
          )}
          {statement.isLoading && <LoadingText />}
          {statement.isError && <ErrorText message={errorMessage(statement.error)} />}
          {statement.data && (
            <div className="mt-5">
              <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">
                Statement · invoiced {money(statement.data.invoicedTotal)} · paid {money(statement.data.paidTotal)}
              </div>
              <Table>
                <THead>
                  <Th>Invoice</Th>
                  <Th>Order</Th>
                  <Th>Date</Th>
                  <Th>Due</Th>
                  <Th>Status</Th>
                  <Th className="text-right">Total</Th>
                  <Th className="text-right">Paid</Th>
                  <Th className="text-right">Outstanding</Th>
                </THead>
                <TBody>
                  {statement.data.invoices.length === 0 && <EmptyRow colSpan={8} message="No invoices issued yet." />}
                  {statement.data.invoices.map((invoice) => (
                    <Tr key={invoice.id}>
                      <Td className="font-mono text-[11px] font-semibold text-ink">{invoice.invoiceNo}</Td>
                      <Td className="font-mono text-[11px]">{invoice.orderNo}</Td>
                      <Td className="text-xs">{dateOnly(invoice.invoiceDate)}</Td>
                      <Td className="text-xs">{dateOnly(invoice.dueDate)}</Td>
                      <Td>
                        <Badge tone={statusTone(invoice.status)}>{humanize(invoice.status)}</Badge>
                      </Td>
                      <Td className="text-right text-xs">{money(invoice.totalAmount)}</Td>
                      <Td className="text-right text-xs">{money(invoice.paidAmount)}</Td>
                      <Td className="text-right text-xs">{money(invoice.outstandingAmount)}</Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
              <div className="mt-4 mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">Receipts</div>
              <Table>
                <THead>
                  <Th>Receipt</Th>
                  <Th>Date</Th>
                  <Th>Method</Th>
                  <Th>Reference</Th>
                  <Th className="text-right">Amount</Th>
                  <Th className="text-right">Unallocated</Th>
                </THead>
                <TBody>
                  {statement.data.receipts.length === 0 && <EmptyRow colSpan={6} message="No receipts captured yet." />}
                  {statement.data.receipts.map((receipt) => (
                    <Tr key={receipt.id}>
                      <Td className="font-mono text-[11px] font-semibold text-ink">{receipt.receiptNo}</Td>
                      <Td className="text-xs">{formatDateTime(receipt.receiptDate)}</Td>
                      <Td className="text-xs">{humanize(receipt.method)}</Td>
                      <Td className="text-xs">{receipt.reference ?? "—"}</Td>
                      <Td className="text-right text-xs">{money(receipt.amount)}</Td>
                      <Td className="text-right text-xs">{money(receipt.unallocatedAmount)}</Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
            </div>
          )}
        </Card>
      )}

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Price lists</h2>
            <p className="mt-0.5 text-xs text-muted">Customer-specific contract pricing used when quotations omit a unit price</p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Select aria-label="Filter price list by customer" value={filterCustomerId} onChange={(event) => setFilterCustomerId(event.target.value)} className="w-56">
              <option value="">All customers</option>
              {list.map((customer) => (
                <option key={customer.id} value={customer.id}>
                  {customer.code} · {customer.name}
                </option>
              ))}
            </Select>
            {canManage && <Button onClick={() => setPriceOpen(true)}>Upsert price</Button>}
          </div>
        </div>
        {priceLists.isLoading && <LoadingText />}
        {priceLists.isError && <ErrorText message={errorMessage(priceLists.error)} />}
        {priceLists.data && (
          <Table>
            <THead>
              <Th>Customer</Th>
              <Th>Item</Th>
              <Th className="text-right">Unit price</Th>
              <Th>Valid from</Th>
              <Th>Valid to</Th>
            </THead>
            <TBody>
              {prices.length === 0 && <EmptyRow colSpan={5} message="No price list entries." />}
              {prices.map((price) => (
                <Tr key={price.id}>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{price.customerCode}</span> · {price.customerName}
                  </Td>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{price.itemCode}</span> · {price.itemName}
                  </Td>
                  <Td className="text-right text-xs font-semibold">{money(price.unitPrice)}</Td>
                  <Td className="text-xs">{dateOnly(price.validFrom)}</Td>
                  <Td className="text-xs">{dateOnly(price.validTo)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {newOpen && (
        <NewCustomerModal
          onClose={() => setNewOpen(false)}
          onDone={(message) => {
            setNewOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {priceOpen && (
        <UpsertPriceModal
          customers={list}
          items={itemList}
          onClose={() => setPriceOpen(false)}
          onDone={(message) => {
            setPriceOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function NewCustomerModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [contactName, setContactName] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [creditLimit, setCreditLimit] = useState("10000");
  const [terms, setTerms] = useState("30");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!code.trim() || !name.trim()) {
      setError("Code and name are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<CustomerResponse>(
        api.POST("/api/v1/sales/customers", {
          body: {
            code: code.trim().toUpperCase(),
            name: name.trim(),
            contactName: contactName.trim() || null,
            email: email.trim() || null,
            phone: phone.trim() || null,
            creditLimit: Number(creditLimit) || 0,
            paymentTermsDays: Number(terms) || 0,
          },
        }),
      );
      onDone(`Customer ${created.code} created.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New customer"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="new-customer-form" disabled={busy}>
            {busy ? "Saving…" : "Create customer"}
          </Button>
        </>
      }
    >
      <form id="new-customer-form" className="grid gap-3 sm:grid-cols-2" onSubmit={submit}>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Code</span>
          <TextInput value={code} onChange={(event) => setCode(event.target.value)} placeholder="CUST-1004" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="Legal customer name" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Contact person</span>
          <TextInput value={contactName} onChange={(event) => setContactName(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Email</span>
          <TextInput type="email" value={email} onChange={(event) => setEmail(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Phone</span>
          <TextInput value={phone} onChange={(event) => setPhone(event.target.value)} />
        </label>
        <div className="grid grid-cols-2 gap-3">
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Credit limit</span>
            <TextInput type="number" min="0" step="0.01" value={creditLimit} onChange={(event) => setCreditLimit(event.target.value)} />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Terms (days)</span>
            <TextInput type="number" min="0" step="1" value={terms} onChange={(event) => setTerms(event.target.value)} />
          </label>
        </div>
      </form>
      <ErrorText message={error} />
    </Modal>
  );
}

function UpsertPriceModal({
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
  const [itemId, setItemId] = useState(items[0]?.id ?? "");
  const [unitPrice, setUnitPrice] = useState("");
  const [validFrom, setValidFrom] = useState(todayIso());
  const [validTo, setValidTo] = useState(nextYearIso());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!customerId || !itemId || !unitPrice) {
      setError("Customer, item and unit price are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const saved = await unwrap<PriceListResponse>(
        api.POST("/api/v1/sales/price-lists", {
          body: { customerId, itemId, unitPrice: Number(unitPrice), validFrom, validTo },
        }),
      );
      onDone(`Price saved: ${saved.customerCode} · ${saved.itemCode} at ${money(saved.unitPrice)}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="Upsert price list entry"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="upsert-price-form" disabled={busy}>
            {busy ? "Saving…" : "Save price"}
          </Button>
        </>
      }
    >
      <form id="upsert-price-form" className="grid gap-3 sm:grid-cols-2" onSubmit={submit}>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Customer</span>
          <Select aria-label="Customer" value={customerId} onChange={(event) => setCustomerId(event.target.value)}>
            {customers.map((customer) => (
              <option key={customer.id} value={customer.id}>
                {customer.code} · {customer.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Item</span>
          <Select aria-label="Item" value={itemId} onChange={(event) => setItemId(event.target.value)}>
            {items.length === 0 && <option value="">No items available</option>}
            {items.map((item) => (
              <option key={item.id} value={item.id}>
                {item.code} · {item.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Unit price</span>
          <TextInput type="number" min="0" step="0.01" value={unitPrice} onChange={(event) => setUnitPrice(event.target.value)} />
        </label>
        <div className="grid grid-cols-2 gap-3">
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Valid from</span>
            <TextInput type="date" value={validFrom} onChange={(event) => setValidFrom(event.target.value)} />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Valid to</span>
            <TextInput type="date" value={validTo} onChange={(event) => setValidTo(event.target.value)} />
          </label>
        </div>
      </form>
      <ErrorText message={error} />
    </Modal>
  );
}
