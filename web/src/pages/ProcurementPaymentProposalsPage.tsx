import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type PaymentProposalResponse,
  type PaymentResponse,
  type VendorInvoiceResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, statusTone } from "../lib/ops";

export function ProcurementPaymentProposalsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("finance.payment.propose") ||
    hasPermission("finance.payment.approve") ||
    hasPermission("finance.gl.read");
  if (!allowed) {
    return <NoAccess permission="finance.payment.propose" />;
  }
  return <PaymentProposalsContent />;
}

function PaymentProposalsContent() {
  const { hasPermission } = useAuth();
  const canPropose = hasPermission("finance.payment.propose");
  const canPay = hasPermission("finance.payment.approve");
  const queryClient = useQueryClient();
  const [selected, setSelected] = useState<string[]>([]);
  const [notes, setNotes] = useState("");
  const [createBusy, setCreateBusy] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [payTarget, setPayTarget] = useState<PaymentProposalResponse | null>(null);
  const [payBusy, setPayBusy] = useState(false);
  const [payError, setPayError] = useState<string | null>(null);

  const proposals = useQuery({
    queryKey: ["procurement", "payment-proposals"],
    queryFn: () => unwrap<PaymentProposalResponse[]>(api.GET("/api/v1/procurement/payment-proposals")),
  });
  const payments = useQuery({
    queryKey: ["procurement", "payments"],
    queryFn: () => unwrap<PaymentResponse[]>(api.GET("/api/v1/procurement/payments")),
  });
  const invoices = useQuery({
    queryKey: ["procurement", "vendor-invoices"],
    queryFn: () => unwrap<VendorInvoiceResponse[]>(api.GET("/api/v1/procurement/vendor-invoices")),
  });

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["procurement"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  const proposalRows = proposals.data ?? [];
  const paymentRows = payments.data ?? [];
  const invoiceRows = invoices.data ?? [];
  const blockedInvoiceIds = new Set(
    proposalRows
      .filter((proposal) => proposal.status === "draft" || proposal.status === "pending" || proposal.status === "approved")
      .flatMap((proposal) => proposal.lines.map((line) => line.invoiceId)),
  );
  const payableInvoices = invoiceRows.filter((invoice) => invoice.status === "released" && !blockedInvoiceIds.has(invoice.id));
  const selectedTotal = payableInvoices.filter((invoice) => selected.includes(invoice.id)).reduce((sum, invoice) => sum + num(invoice.totalAmount), 0);
  const releasedTotal = invoiceRows.filter((invoice) => invoice.status === "released").reduce((sum, invoice) => sum + num(invoice.totalAmount), 0);
  const paidTotal = paymentRows.reduce((sum, payment) => sum + num(payment.amount), 0);
  const draftCount = proposalRows.filter((proposal) => proposal.status === "draft").length;
  const pendingCount = proposalRows.filter((proposal) => proposal.status === "pending").length;

  function toggleInvoice(id: string) {
    setSelected((current) => (current.includes(id) ? current.filter((entry) => entry !== id) : [...current, id]));
  }

  async function createProposal() {
    if (selected.length === 0) {
      setCreateError("Select at least one released invoice.");
      return;
    }
    setCreateBusy(true);
    setCreateError(null);
    setSuccess(null);
    try {
      const created = await unwrap<PaymentProposalResponse>(
        api.POST("/api/v1/procurement/payment-proposals", {
          body: { invoiceIds: selected, notes: notes.trim() || null },
        }),
      );
      setSuccess(`Payment proposal ${created.proposalNo} created as draft for ${money(created.totalAmount)} (${created.lines.length} invoice(s)).`);
      setSelected([]);
      setNotes("");
      refresh();
    } catch (caught) {
      setCreateError(errorMessage(caught));
    } finally {
      setCreateBusy(false);
    }
  }

  async function submitProposal(proposal: PaymentProposalResponse) {
    setBusyId(proposal.id);
    setError(null);
    setSuccess(null);
    try {
      const submitted = await unwrap<PaymentProposalResponse>(
        api.POST("/api/v1/procurement/payment-proposals/{id}/submit", { params: { path: { id: proposal.id } } }),
      );
      setSuccess(`Payment proposal ${submitted.proposalNo} submitted for approval.`);
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  async function payProposal() {
    if (!payTarget) {
      return;
    }
    setPayBusy(true);
    setPayError(null);
    try {
      const paid = await unwrap<PaymentProposalResponse>(
        api.POST("/api/v1/procurement/payment-proposals/{id}/pay", { params: { path: { id: payTarget.id } } }),
      );
      setSuccess(`Payment proposal ${paid.proposalNo} paid for ${money(paid.totalAmount)} — invoices settled and GL Dr 2100 / Cr 1000 posted.`);
      setError(null);
      setPayTarget(null);
      refresh();
    } catch (caught) {
      setPayError(errorMessage(caught));
    } finally {
      setPayBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Payment Proposals"
        subtitle="Group released invoices into a maker-checker payment run: propose, approve through workflow, then post payments and settle AP"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard
          label="Released unpaid"
          value={money(releasedTotal)}
          hint={`${invoiceRows.filter((invoice) => invoice.status === "released").length} invoice(s) awaiting payment`}
        />
        <StatCard label="Draft proposals" value={draftCount} hint={`${pendingCount} awaiting approval`} />
        <StatCard label="Paid to date" value={money(paidTotal)} hint={`${paymentRows.length} payment(s) recorded`} />
        <StatCard label="Control" value="SoD" hint="Proposer cannot approve own run; approver cannot capture invoices" />
      </div>

      {canPropose && (
        <Card title="Create payment proposal">
          {invoices.isLoading && <LoadingText />}
          {invoices.isError && <ErrorText message={errorMessage(invoices.error)} />}
          {invoices.data && payableInvoices.length === 0 && (
            <p className="text-sm text-muted">No released invoices are available for payment. Release a vendor invoice in Three-Way Match first.</p>
          )}
          {payableInvoices.length > 0 && (
            <div className="space-y-3">
              <div className="overflow-x-auto rounded-xl border border-line">
                <table className="w-full text-left text-sm">
                  <thead className="bg-paper/60 text-[11px] uppercase tracking-wide text-muted">
                    <tr>
                      <th className="px-3 py-2">Pay</th>
                      <th className="px-3 py-2">Invoice</th>
                      <th className="px-3 py-2">Vendor</th>
                      <th className="px-3 py-2">PO</th>
                      <th className="px-3 py-2 text-right">Amount</th>
                    </tr>
                  </thead>
                  <tbody>
                    {payableInvoices.map((invoice) => (
                      <tr key={invoice.id} className="border-t border-line">
                        <td className="px-3 py-2">
                          <input
                            type="checkbox"
                            aria-label={`Select ${invoice.invoiceNo}`}
                            checked={selected.includes(invoice.id)}
                            onChange={() => toggleInvoice(invoice.id)}
                          />
                        </td>
                        <td className="px-3 py-2">
                          <div className="font-mono text-xs font-semibold">{invoice.invoiceNo}</div>
                          <div className="text-[11px] text-muted">{invoice.vendorInvoiceNo}</div>
                        </td>
                        <td className="px-3 py-2 text-sm">{invoice.vendorName}</td>
                        <td className="px-3 py-2 font-mono text-xs">{invoice.orderNo}</td>
                        <td className="px-3 py-2 text-right font-mono font-semibold">{money(invoice.totalAmount)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div className="grid gap-3 sm:grid-cols-[1fr_auto]">
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Notes</span>
                  <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="e.g. Weekly payment run" />
                </label>
                <div className="flex items-end gap-3">
                  <div className="pb-2 text-sm">
                    Selected <strong className="font-mono">{money(selectedTotal)}</strong>
                  </div>
                  <Button onClick={() => void createProposal()} disabled={createBusy || selected.length === 0}>
                    {createBusy ? "Creating…" : "Create draft proposal"}
                  </Button>
                </div>
              </div>
            </div>
          )}
          <ErrorText message={createError} />
        </Card>
      )}

      <Card title="Payment proposals">
        {proposals.isLoading && <LoadingText />}
        {proposals.isError && <ErrorText message={errorMessage(proposals.error)} />}
        {proposals.data && (
          <Table>
            <THead>
              <Th>Proposal</Th>
              <Th>Status</Th>
              <Th>Invoices</Th>
              <Th className="text-right">Total</Th>
              <Th>Notes</Th>
              <Th>Created</Th>
              <Th>Paid at</Th>
              <Th />
            </THead>
            <TBody>
              {proposalRows.length === 0 && <EmptyRow colSpan={8} message="No payment proposals yet." />}
              {proposalRows.map((proposal) => {
                const editable = proposal.status === "draft" || proposal.status === "rejected";
                const busy = busyId === proposal.id;
                return (
                  <Tr key={proposal.id}>
                    <Td className="font-mono text-xs font-semibold">{proposal.proposalNo}</Td>
                    <Td>
                      <Badge tone={statusTone(proposal.status)}>{humanize(proposal.status)}</Badge>
                      {proposal.workflowStatus && <div className="mt-1 text-[11px] text-muted">Workflow: {humanize(proposal.workflowStatus)}</div>}
                    </Td>
                    <Td className="text-xs">
                      {proposal.lines.map((line) => (
                        <div key={line.id} className="mb-1 last:mb-0">
                          <span className="font-mono">{line.invoiceNo}</span> · {line.vendorName} · <span className="font-mono">{money(line.amount)}</span>
                          <span className="text-muted"> ({line.vendorInvoiceNo})</span>
                        </div>
                      ))}
                    </Td>
                    <Td className="text-right font-mono font-semibold">{money(proposal.totalAmount)}</Td>
                    <Td className="max-w-[160px] truncate text-xs text-muted">{proposal.notes ?? "—"}</Td>
                    <Td className="whitespace-nowrap text-xs text-muted">{formatDateTime(proposal.createdAt)}</Td>
                    <Td className="whitespace-nowrap text-xs text-muted">{formatDateTime(proposal.paidAt)}</Td>
                    <Td>
                      <div className="flex flex-wrap gap-1.5">
                        {canPropose && editable && (
                          <Button size="sm" onClick={() => void submitProposal(proposal)} disabled={busy}>
                            {busy ? "…" : "Submit"}
                          </Button>
                        )}
                        {canPay && proposal.status === "approved" && (
                          <Button
                            size="sm"
                            onClick={() => {
                              setPayTarget(proposal);
                              setPayError(null);
                            }}
                          >
                            Pay
                          </Button>
                        )}
                      </div>
                    </Td>
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
        <p className="mt-3 text-xs text-muted">
          Paying a proposal marks its invoices paid, creates a payment record per invoice, clears GL AP Control 2100 against Cash & Bank 1000, and
          keeps the AP subledger reconciled.
        </p>
      </Card>

      <Card title="Payment records">
        {payments.isLoading && <LoadingText />}
        {payments.isError && <ErrorText message={errorMessage(payments.error)} />}
        {payments.data && (
          <Table>
            <THead>
              <Th>Payment</Th>
              <Th>Proposal</Th>
              <Th>Invoice</Th>
              <Th>Vendor</Th>
              <Th className="text-right">Amount</Th>
              <Th>Paid at</Th>
            </THead>
            <TBody>
              {paymentRows.length === 0 && <EmptyRow colSpan={6} message="No payments recorded yet." />}
              {paymentRows.map((payment) => (
                <Tr key={payment.id}>
                  <Td className="font-mono text-xs font-semibold">{payment.paymentNo}</Td>
                  <Td className="font-mono text-xs">{payment.proposalNo}</Td>
                  <Td className="font-mono text-xs">{payment.invoiceNo}</Td>
                  <Td>{payment.vendorName}</Td>
                  <Td className="text-right font-mono font-semibold">{money(payment.amount)}</Td>
                  <Td className="whitespace-nowrap text-xs text-muted">{formatDateTime(payment.paidAt)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      <Modal
        open={payTarget !== null}
        title={`Post payment run — ${payTarget?.proposalNo ?? ""}`}
        onClose={() => setPayTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setPayTarget(null)}>
              Cancel
            </Button>
            <Button onClick={() => void payProposal()} disabled={payBusy}>
              {payBusy ? "Posting…" : "Confirm & pay"}
            </Button>
          </>
        }
      >
        {payTarget && (
          <div className="space-y-2">
            <p className="text-sm text-ink-2">
              This marks {payTarget.lines.length} invoice(s) as paid, records a payment per invoice and posts the GL settlement. This action cannot be
              reversed.
            </p>
            <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
              {payTarget.lines.map((line) => (
                <div key={line.id} className="flex justify-between py-0.5">
                  <span>
                    <span className="font-mono text-xs">{line.invoiceNo}</span> · {line.vendorName}
                  </span>
                  <span className="font-mono">{money(line.amount)}</span>
                </div>
              ))}
              <div className="mt-2 flex justify-between border-t border-line pt-2 font-semibold">
                <span>Total payment</span>
                <span className="font-mono">{money(payTarget.totalAmount)}</span>
              </div>
            </div>
          </div>
        )}
        <ErrorText message={payError} />
      </Modal>
    </div>
  );
}
