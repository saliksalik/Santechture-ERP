import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, StatCard, SuccessText, TextArea, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type ArAgeingResponse,
  type ComplaintResponse,
  type CustomerReceiptResponse,
  type CustomerResponse,
  type CustomerStatementResponse,
  type SalesOrderResponse,
} from "../lib/api/client";
import { hasAnyPermission, SALES_READ_PERMISSIONS } from "../lib/access";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, statusTone } from "../lib/ops";

export function SalesCollectionsPage() {
  const { hasPermission } = useAuth();
  if (!hasAnyPermission(hasPermission, SALES_READ_PERMISSIONS)) {
    return <NoAccess permission="sales.receipt.manage" />;
  }
  return <CollectionsContent />;
}

function CollectionsContent() {
  const { hasPermission } = useAuth();
  const canReceipt = hasPermission("sales.receipt.manage");
  const canComplain = hasPermission("sales.complaint.manage");
  const queryClient = useQueryClient();
  const [receiptOpen, setReceiptOpen] = useState(false);
  const [complaintOpen, setComplaintOpen] = useState(false);
  const [resolving, setResolving] = useState<ComplaintResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const ageing = useQuery({
    queryKey: ["sales", "ar-ageing"],
    queryFn: () => unwrap<ArAgeingResponse>(api.GET("/api/v1/sales/ar-ageing")),
    refetchInterval: 20_000,
  });
  const receipts = useQuery({
    queryKey: ["sales", "receipts"],
    queryFn: () => unwrap<CustomerReceiptResponse[]>(api.GET("/api/v1/sales/receipts")),
    refetchInterval: 20_000,
  });
  const complaints = useQuery({
    queryKey: ["sales", "complaints"],
    queryFn: () => unwrap<ComplaintResponse[]>(api.GET("/api/v1/sales/complaints")),
    refetchInterval: 20_000,
  });
  const customers = useQuery({
    queryKey: ["sales", "customers"],
    enabled: canReceipt || canComplain,
    queryFn: () => unwrap<CustomerResponse[]>(api.GET("/api/v1/sales/customers")),
  });
  const orders = useQuery({
    queryKey: ["sales", "orders", "complaints"],
    enabled: canComplain,
    queryFn: () => unwrap<SalesOrderResponse[]>(api.GET("/api/v1/sales/orders")),
  });

  const ageingData = ageing.data;
  const receiptList = receipts.data ?? [];
  const complaintList = complaints.data ?? [];
  const customerList = customers.data ?? [];
  const openComplaints = complaintList.filter((complaint) => complaint.status !== "resolved").length;
  const collectedTotal = receiptList.reduce((total, receipt) => total + num(receipt.amount), 0);

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["sales"] });
    void queryClient.invalidateQueries({ queryKey: ["reporting"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Collections & AR"
        subtitle="Receipts with oldest-first or manual allocation, AR ageing buckets, and customer complaint log linked to batches and orders"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Total outstanding" value={money(ageingData?.totalOutstanding ?? 0)} hint="Open customer receivable" hintTone={num(ageingData?.totalOutstanding ?? 0) > 0 ? "warn" : "good"} />
        <StatCard label="Receipts captured" value={String(receiptList.length)} hint={`${collectedTotal > 0 ? money(collectedTotal) : "0.00"} collected`} />
        <StatCard label="Open complaints" value={String(openComplaints)} hint={`${complaintList.length} total logged`} hintTone={openComplaints > 0 ? "warn" : "good"} />
        <StatCard label="AR ageing as of" value={ageingData ? formatDateTime(ageingData.generatedAt).split(",")[0] : "-"} hint="Buckets 0-30 / 31-60 / 61-90 / 90+" />
      </div>

      <Card>
        <div className="mb-3">
          <h2 className="text-[15px] font-semibold text-ink">AR ageing</h2>
          <p className="mt-0.5 text-xs text-muted">Outstanding invoices bucketed by age from invoice date</p>
        </div>
        {ageing.isLoading && <LoadingText />}
        {ageing.isError && <ErrorText message={errorMessage(ageing.error)} />}
        {ageingData && (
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
              {ageingData.rows.length === 0 && <EmptyRow colSpan={6} message="No outstanding receivables - all invoices settled." />}
              {ageingData.rows.map((row) => (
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
        )}
      </Card>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Receipts</h2>
            <p className="mt-0.5 text-xs text-muted">Auto-allocation settles oldest open invoices first; any remainder stays on account as customer advance</p>
          </div>
          {canReceipt && <Button onClick={() => setReceiptOpen(true)}>New receipt</Button>}
        </div>
        {receipts.isLoading && <LoadingText />}
        {receipts.isError && <ErrorText message={errorMessage(receipts.error)} />}
        {receipts.data && (
          <Table>
            <THead>
              <Th>Receipt</Th>
              <Th>Customer</Th>
              <Th>Date</Th>
              <Th>Method</Th>
              <Th>Reference</Th>
              <Th className="text-right">Amount</Th>
              <Th className="text-right">Unallocated</Th>
              <Th>Allocations</Th>
            </THead>
            <TBody>
              {receiptList.length === 0 && <EmptyRow colSpan={8} message="No receipts captured yet." />}
              {receiptList.map((receipt) => (
                <Tr key={receipt.id}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{receipt.receiptNo}</Td>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{receipt.customerCode}</span> · {receipt.customerName}
                  </Td>
                  <Td className="whitespace-nowrap text-xs">{formatDateTime(receipt.receiptDate)}</Td>
                  <Td className="text-xs">{humanize(receipt.method)}</Td>
                  <Td className="text-xs">{receipt.reference ?? "-"}</Td>
                  <Td className="text-right text-xs font-semibold">{money(receipt.amount)}</Td>
                  <Td className="text-right text-xs">{money(receipt.unallocatedAmount)}</Td>
                  <Td className="text-[11px] text-muted">
                    {receipt.allocations.length === 0 ? (
                      "Unallocated advance"
                    ) : (
                      receipt.allocations.map((allocation) => (
                        <div key={allocation.invoiceId}>
                          <span className="font-mono text-ink">{allocation.invoiceNo}</span> · {money(allocation.amount)}
                        </div>
                      ))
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
            <h2 className="text-[15px] font-semibold text-ink">Customer complaints</h2>
            <p className="mt-0.5 text-xs text-muted">Complaint log linked to customer, order, invoice and batch for quality traceability</p>
          </div>
          {canComplain && <Button onClick={() => setComplaintOpen(true)}>Log complaint</Button>}
        </div>
        {complaints.isLoading && <LoadingText />}
        {complaints.isError && <ErrorText message={errorMessage(complaints.error)} />}
        {complaints.data && (
          <Table>
            <THead>
              <Th>Complaint</Th>
              <Th>Customer</Th>
              <Th>Order / invoice</Th>
              <Th>Batch</Th>
              <Th>Severity</Th>
              <Th>Status</Th>
              <Th>Description / resolution</Th>
              <Th>Raised</Th>
              <Th />
            </THead>
            <TBody>
              {complaintList.length === 0 && <EmptyRow colSpan={9} message="No customer complaints logged." />}
              {complaintList.map((complaint) => (
                <Tr key={complaint.id}>
                  <Td className="font-mono text-[11px] font-semibold text-ink">{complaint.complaintNo}</Td>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{complaint.customerCode}</span> · {complaint.customerName}
                  </Td>
                  <Td className="text-[11px] text-muted">
                    <div className="font-mono text-ink">{complaint.orderNo ?? "-"}</div>
                    <div className="font-mono">{complaint.invoiceNo ?? ""}</div>
                  </Td>
                  <Td className="font-mono text-[11px]">{complaint.batchNo ?? "-"}</Td>
                  <Td>
                    <Badge tone={statusTone(complaint.severity)}>{humanize(complaint.severity)}</Badge>
                  </Td>
                  <Td>
                    <Badge tone={statusTone(complaint.status)}>{humanize(complaint.status)}</Badge>
                  </Td>
                  <Td className="max-w-[260px] text-xs">
                    <div>{complaint.description}</div>
                    {complaint.resolutionNotes && <div className="mt-0.5 text-[11px] text-success">{complaint.resolutionNotes}</div>}
                  </Td>
                  <Td className="whitespace-nowrap text-[11px] text-muted">
                    <div>{formatDateTime(complaint.raisedAt)}</div>
                    {complaint.resolvedAt && <div>Resolved {formatDateTime(complaint.resolvedAt)}</div>}
                  </Td>
                  <Td>
                    {canComplain && complaint.status !== "resolved" && (
                      <Button size="sm" variant="secondary" onClick={() => setResolving(complaint)}>
                        Resolve
                      </Button>
                    )}
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {receiptOpen && (
        <NewReceiptModal
          customers={customerList}
          onClose={() => setReceiptOpen(false)}
          onDone={(message) => {
            setReceiptOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {complaintOpen && (
        <NewComplaintModal
          customers={customerList}
          orders={orders.data ?? []}
          onClose={() => setComplaintOpen(false)}
          onDone={(message) => {
            setComplaintOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {resolving && (
        <ResolveComplaintModal
          complaint={resolving}
          onClose={() => setResolving(null)}
          onDone={(message) => {
            setResolving(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function NewReceiptModal({
  customers,
  onClose,
  onDone,
}: {
  customers: CustomerResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [customerId, setCustomerId] = useState(customers[0]?.id ?? "");
  const [amount, setAmount] = useState("");
  const [method, setMethod] = useState("bank_transfer");
  const [reference, setReference] = useState("");
  const [notes, setNotes] = useState("");
  const [manual, setManual] = useState(false);
  const [allocationInputs, setAllocationInputs] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const statement = useQuery({
    queryKey: ["sales", "statement", customerId, "receipt-modal"],
    enabled: manual && customerId !== "",
    queryFn: () =>
      unwrap<CustomerStatementResponse>(api.GET("/api/v1/sales/customers/{customerId}/statement", { params: { path: { customerId } } })),
  });
  const openInvoices = (statement.data?.invoices ?? []).filter((invoice) => num(invoice.outstandingAmount) > 0);

  function updateAllocation(invoiceId: string, value: string) {
    setAllocationInputs((current) => ({ ...current, [invoiceId]: value }));
  }

  async function submit(event: FormEvent) {
    event.preventDefault();
    const numericAmount = Number(amount);
    if (!customerId || !Number.isFinite(numericAmount) || numericAmount <= 0) {
      setError("Select a customer and enter a positive amount.");
      return;
    }
    let payloadAllocations: { invoiceId: string; amount: number }[] | null = null;
    if (manual) {
      payloadAllocations = openInvoices
        .map((invoice) => ({ invoiceId: invoice.id, amount: Number(allocationInputs[invoice.id] ?? "") }))
        .filter((row) => Number.isFinite(row.amount) && row.amount > 0);
      if (payloadAllocations.length === 0) {
        setError("Enter an allocation amount for at least one invoice, or switch back to automatic allocation.");
        return;
      }
      const allocated = payloadAllocations.reduce((total, row) => total + row.amount, 0);
      if (allocated > numericAmount) {
        setError("Manual allocations cannot exceed the receipt amount.");
        return;
      }
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<CustomerReceiptResponse>(
        api.POST("/api/v1/sales/receipts", {
          body: {
            customerId,
            amount: numericAmount,
            method,
            reference: reference.trim() || null,
            notes: notes.trim() || null,
            allocations: payloadAllocations,
          },
        }),
      );
      const allocatedTotal = created.allocations.reduce((total, row) => total + num(row.amount), 0);
      onDone(
        `Receipt ${created.receiptNo} recorded for ${money(created.amount)} - allocated ${money(allocatedTotal)}, unallocated ${money(created.unallocatedAmount)}.`,
      );
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New customer receipt"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="new-receipt-form" disabled={busy}>
            {busy ? "Saving…" : "Record receipt"}
          </Button>
        </>
      }
    >
      <form id="new-receipt-form" className="space-y-3" onSubmit={submit}>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Customer</span>
          <Select aria-label="Receipt customer" value={customerId} onChange={(event) => setCustomerId(event.target.value)}>
            {customers.length === 0 && <option value="">No customers</option>}
            {customers.map((customer) => (
              <option key={customer.id} value={customer.id}>
                {customer.code} · {customer.name}
              </option>
            ))}
          </Select>
        </label>
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Amount</span>
            <TextInput aria-label="Receipt amount" type="number" min="0.01" step="0.01" value={amount} onChange={(event) => setAmount(event.target.value)} placeholder="0.00" />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Method</span>
            <Select aria-label="Receipt method" value={method} onChange={(event) => setMethod(event.target.value)}>
              <option value="bank_transfer">Bank transfer</option>
              <option value="cash">Cash</option>
              <option value="cheque">Cheque</option>
              <option value="card">Card</option>
            </Select>
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Reference</span>
            <TextInput value={reference} onChange={(event) => setReference(event.target.value)} placeholder="TT / cheque / cash reference" />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Notes</span>
            <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional notes" />
          </label>
        </div>
        <label className="flex items-center gap-2 text-sm text-ink-2">
          <input type="checkbox" checked={manual} onChange={(event) => setManual(event.target.checked)} className="h-4 w-4 rounded border-line" />
          Manual allocation (otherwise oldest open invoices are settled first)
        </label>
        {manual && (
          <div className="rounded-md border border-line bg-paper/50 p-3">
            <div className="mb-2 text-[11px] font-semibold uppercase tracking-wide text-muted">Open invoices for selected customer</div>
            {statement.isLoading && <LoadingText />}
            {statement.isError && <ErrorText message={errorMessage(statement.error)} />}
            {statement.data && openInvoices.length === 0 && <p className="text-xs text-muted">No open invoices to allocate.</p>}
            {openInvoices.length > 0 && (
              <div className="space-y-2">
                {openInvoices.map((invoice) => (
                  <div key={invoice.id} className="flex items-center gap-2">
                    <span className="min-w-0 flex-1 font-mono text-[11px] font-semibold text-ink">{invoice.invoiceNo}</span>
                    <span className="text-[11px] text-muted">outstanding {money(invoice.outstandingAmount)}</span>
                    <TextInput
                      aria-label={`Allocation for ${invoice.invoiceNo}`}
                      type="number"
                      min="0"
                      max={num(invoice.outstandingAmount)}
                      step="0.01"
                      value={allocationInputs[invoice.id] ?? ""}
                      onChange={(event) => updateAllocation(invoice.id, event.target.value)}
                      className="w-28"
                      placeholder="0.00"
                    />
                  </div>
                ))}
              </div>
            )}
          </div>
        )}
      </form>
      <ErrorText message={error} />
    </Modal>
  );
}

function NewComplaintModal({
  customers,
  orders,
  onClose,
  onDone,
}: {
  customers: CustomerResponse[];
  orders: SalesOrderResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [customerId, setCustomerId] = useState(customers[0]?.id ?? "");
  const [salesOrderId, setSalesOrderId] = useState("");
  const [batchNo, setBatchNo] = useState("");
  const [severity, setSeverity] = useState("medium");
  const [description, setDescription] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const customerOrders = orders.filter((order) => order.customerId === customerId);

  async function submit() {
    if (!customerId || !description.trim()) {
      setError("Customer and description are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<ComplaintResponse>(
        api.POST("/api/v1/sales/complaints", {
          body: {
            customerId,
            salesOrderId: salesOrderId || null,
            invoiceId: null,
            batchNo: batchNo.trim() || null,
            description: description.trim(),
            severity,
          },
        }),
      );
      onDone(`Complaint ${created.complaintNo} logged (${humanize(created.severity)}).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="Log customer complaint"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Log complaint"}
          </Button>
        </>
      }
    >
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Customer</span>
        <Select
          aria-label="Complaint customer"
          value={customerId}
          onChange={(event) => {
            setCustomerId(event.target.value);
            setSalesOrderId("");
          }}
        >
          {customers.length === 0 && <option value="">No customers</option>}
          {customers.map((customer) => (
            <option key={customer.id} value={customer.id}>
              {customer.code} · {customer.name}
            </option>
          ))}
        </Select>
      </label>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Sales order (optional)</span>
          <Select aria-label="Complaint order" value={salesOrderId} onChange={(event) => setSalesOrderId(event.target.value)}>
            <option value="">Not linked</option>
            {customerOrders.map((order) => (
              <option key={order.id} value={order.id}>
                {order.orderNo} · {order.status}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Batch no (optional)</span>
          <TextInput value={batchNo} onChange={(event) => setBatchNo(event.target.value)} placeholder="Affected batch" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Severity</span>
          <Select aria-label="Complaint severity" value={severity} onChange={(event) => setSeverity(event.target.value)}>
            <option value="low">Low</option>
            <option value="medium">Medium</option>
            <option value="high">High</option>
          </Select>
        </label>
      </div>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Description</span>
        <TextArea rows={3} value={description} onChange={(event) => setDescription(event.target.value)} placeholder="What the customer reported" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}

function ResolveComplaintModal({
  complaint,
  onClose,
  onDone,
}: {
  complaint: ComplaintResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!notes.trim()) {
      setError("Resolution notes are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const resolved = await unwrap<ComplaintResponse>(
        api.POST("/api/v1/sales/complaints/{id}/resolve", {
          params: { path: { id: complaint.id } },
          body: { resolutionNotes: notes.trim() },
        }),
      );
      onDone(`Complaint ${resolved.complaintNo} resolved.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Resolve complaint - ${complaint.complaintNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Resolving…" : "Resolve complaint"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {complaint.customerCode} · {complaint.customerName}
        {complaint.batchNo ? ` · batch ${complaint.batchNo}` : ""}
      </p>
      <p className="text-xs text-muted">{complaint.description}</p>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Resolution notes</span>
        <TextArea rows={3} value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Corrective action and customer response" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}
