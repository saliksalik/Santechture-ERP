import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextArea, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type AccountResponse,
  type BudgetAvailabilityResponse,
  type ItemResponse,
  type PurchaseOrderResponse,
  type PurchaseRequestResponse,
  type VendorResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, qty, statusTone, todayIso } from "../lib/ops";

type LineDraft = { key: number; itemId: string; quantity: string; unitPrice: string };

export function ProcurementRequisitionsPage() {
  const { hasPermission } = useAuth();
  const allowed = hasPermission("procurement.pr.create") || hasPermission("procurement.po.create") || hasPermission("finance.gl.read");
  if (!allowed) {
    return <NoAccess permission="procurement.pr.create" />;
  }
  return <RequisitionsContent />;
}

function RequisitionsContent() {
  const { hasPermission } = useAuth();
  const canCreate = hasPermission("procurement.pr.create");
  const canCreatePo = hasPermission("procurement.po.create");
  const queryClient = useQueryClient();
  const [createOpen, setCreateOpen] = useState(false);
  const [viewTarget, setViewTarget] = useState<PurchaseRequestResponse | null>(null);
  const [attachTarget, setAttachTarget] = useState<PurchaseRequestResponse | null>(null);
  const [attachName, setAttachName] = useState("");
  const [poTarget, setPoTarget] = useState<PurchaseRequestResponse | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const requests = useQuery({
    queryKey: ["procurement", "purchase-requests"],
    queryFn: () => unwrap<PurchaseRequestResponse[]>(api.GET("/api/v1/procurement/purchase-requests")),
  });

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["procurement", "purchase-requests"] });
    void queryClient.invalidateQueries({ queryKey: ["procurement", "purchase-orders"] });
  }

  async function submitRequest(request: PurchaseRequestResponse) {
    setBusyId(request.id);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<PurchaseRequestResponse>(
        api.POST("/api/v1/procurement/purchase-requests/{id}/submit", { params: { path: { id: request.id } } }),
      );
      setSuccess(`Requisition ${updated.prNo} submitted for approval (status: ${humanize(updated.status)}).`);
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  async function cancelRequest(request: PurchaseRequestResponse) {
    setBusyId(request.id);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<PurchaseRequestResponse>(
        api.POST("/api/v1/procurement/purchase-requests/{id}/cancel", { params: { path: { id: request.id } } }),
      );
      setSuccess(`Requisition ${updated.prNo} cancelled.`);
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  async function saveAttachment() {
    if (!attachTarget) {
      return;
    }
    setBusyId(attachTarget.id);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<PurchaseRequestResponse>(
        api.POST("/api/v1/procurement/purchase-requests/{id}/attachment", {
          params: { path: { id: attachTarget.id } },
          body: { attachmentName: attachName.trim() },
        }),
      );
      setSuccess(`Attachment "${updated.attachmentName}" saved on ${updated.prNo}.`);
      setAttachTarget(null);
      setAttachName("");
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
        title="Requisitions"
        subtitle="Purchase requisitions with mandatory attachments, budget checks and amount-based approval routing"
        actions={canCreate ? <Button onClick={() => setCreateOpen(true)}>New requisition</Button> : undefined}
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        {requests.isLoading && <LoadingText />}
        {requests.isError && <ErrorText message={errorMessage(requests.error)} />}
        {requests.data && (
          <Table>
            <THead>
              <Th>PR</Th>
              <Th>Title</Th>
              <Th>Cost centre / Account</Th>
              <Th className="text-right">Total</Th>
              <Th>Status</Th>
              <Th>Attachment</Th>
              <Th>Created</Th>
              <Th />
            </THead>
            <TBody>
              {requests.data.length === 0 && <EmptyRow colSpan={8} message="No purchase requisitions yet." />}
              {requests.data.map((request) => {
                const editable = request.status === "draft" || request.status === "rejected";
                const busy = busyId === request.id;
                return (
                  <Tr key={request.id}>
                    <Td>
                      <div className="font-mono text-xs font-semibold">{request.prNo}</div>
                      <button type="button" onClick={() => setViewTarget(request)} className="mt-0.5 text-[11px] font-semibold text-teal hover:text-teal-2">
                        View lines ({request.lines.length})
                      </button>
                    </Td>
                    <Td>
                      <div className="font-medium">{request.title}</div>
                      {request.justification && <div className="max-w-[260px] truncate text-xs text-muted">{request.justification}</div>}
                    </Td>
                    <Td className="font-mono text-xs">
                      <div>{request.costCentre}</div>
                      <div className="text-muted">
                        {request.accountCode} · {request.accountName}
                      </div>
                    </Td>
                    <Td className="text-right font-mono font-semibold">{money(request.totalAmount)}</Td>
                    <Td>
                      <Badge tone={statusTone(request.status)}>{humanize(request.status)}</Badge>
                      {request.workflowStatus && <div className="mt-1 text-[11px] text-muted">Workflow: {humanize(request.workflowStatus)}</div>}
                    </Td>
                    <Td className="text-xs">
                      {request.attachmentName ? (
                        <span className="text-ink-2">{request.attachmentName}</span>
                      ) : (
                        <Badge tone="warn">Required</Badge>
                      )}
                    </Td>
                    <Td className="whitespace-nowrap text-xs text-muted">{formatDateTime(request.createdAt)}</Td>
                    <Td>
                      <div className="flex flex-wrap gap-1.5">
                        {canCreate && editable && (
                          <>
                            <Button
                              size="sm"
                              variant="secondary"
                              onClick={() => {
                                setAttachTarget(request);
                                setAttachName(request.attachmentName ?? "");
                              }}
                            >
                              Attach
                            </Button>
                            <Button size="sm" onClick={() => void submitRequest(request)} disabled={busy}>
                              {busy ? "…" : "Submit"}
                            </Button>
                            <Button size="sm" variant="ghost" onClick={() => void cancelRequest(request)} disabled={busy}>
                              Cancel
                            </Button>
                          </>
                        )}
                        {canCreatePo && request.status === "approved" && (
                          <Button size="sm" onClick={() => setPoTarget(request)}>
                            Create PO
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
      </Card>
      <p className="text-xs text-muted">
        Requisitions cannot be submitted without an attachment reference and available budget. Requests of 10,000 or more add a second finance
        approval step in the workflow.
      </p>

      {createOpen && (
        <NewRequisitionModal
          onClose={() => setCreateOpen(false)}
          onDone={(message) => {
            setCreateOpen(false);
            setSuccess(message);
            setError(null);
            refresh();
          }}
        />
      )}

      <Modal open={viewTarget !== null} title={`Requisition ${viewTarget?.prNo ?? ""}`} onClose={() => setViewTarget(null)}>
        {viewTarget && (
          <div className="space-y-3">
            <div>
              <div className="text-lg font-semibold">{viewTarget.title}</div>
              <div className="mt-1 flex flex-wrap items-center gap-2 text-xs text-muted">
                <Badge tone={statusTone(viewTarget.status)}>{humanize(viewTarget.status)}</Badge>
                <span>
                  {viewTarget.costCentre} / {viewTarget.accountCode} {viewTarget.accountName}
                </span>
                <span>Requested {formatDateTime(viewTarget.createdAt)}</span>
              </div>
            </div>
            {viewTarget.justification && <p className="text-sm text-ink-2">{viewTarget.justification}</p>}
            <div className="text-xs text-muted">Attachment: {viewTarget.attachmentName ?? "missing"}</div>
            <div className="overflow-x-auto rounded-xl border border-line">
              <table className="w-full text-left text-sm">
                <thead className="bg-paper/60 text-[11px] uppercase tracking-wide text-muted">
                  <tr>
                    <th className="px-3 py-2">Item</th>
                    <th className="px-3 py-2 text-right">Qty</th>
                    <th className="px-3 py-2 text-right">Unit price</th>
                    <th className="px-3 py-2 text-right">Line total</th>
                  </tr>
                </thead>
                <tbody>
                  {viewTarget.lines.map((line) => (
                    <tr key={line.id} className="border-t border-line">
                      <td className="px-3 py-2">
                        <span className="font-mono text-xs text-muted">{line.itemCode}</span> {line.itemName}
                      </td>
                      <td className="px-3 py-2 text-right font-mono">
                        {qty(line.quantity)} {line.uom}
                      </td>
                      <td className="px-3 py-2 text-right font-mono">{money(line.unitPrice)}</td>
                      <td className="px-3 py-2 text-right font-mono font-semibold">{money(line.lineTotal)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="text-right text-sm font-semibold">Total {money(viewTarget.totalAmount)}</div>
          </div>
        )}
      </Modal>

      <Modal
        open={attachTarget !== null}
        title={`Attachment - ${attachTarget?.prNo ?? ""}`}
        onClose={() => setAttachTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setAttachTarget(null)}>
              Cancel
            </Button>
            <Button onClick={() => void saveAttachment()} disabled={busyId !== null}>
              {busyId ? "Saving…" : "Save attachment"}
            </Button>
          </>
        }
      >
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Attachment reference / file name</span>
          <TextInput value={attachName} onChange={(event) => setAttachName(event.target.value)} placeholder="supplier-quote.pdf" />
        </label>
        <p className="text-xs text-muted">An attachment reference is mandatory before a requisition can enter approval.</p>
      </Modal>

      {poTarget && (
        <CreatePoModal
          request={poTarget}
          onClose={() => setPoTarget(null)}
          onDone={(message) => {
            setPoTarget(null);
            setSuccess(message);
            setError(null);
            refresh();
          }}
        />
      )}
    </div>
  );
}

function NewRequisitionModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [title, setTitle] = useState("");
  const [costCentre, setCostCentre] = useState("CC-OPS");
  const [accountCode, setAccountCode] = useState("6100");
  const [justification, setJustification] = useState("");
  const [attachmentName, setAttachmentName] = useState("");
  const [lines, setLines] = useState<LineDraft[]>([{ key: 1, itemId: "", quantity: "1", unitPrice: "" }]);
  const [nextKey, setNextKey] = useState(2);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const accounts = useQuery({
    queryKey: ["finance", "accounts"],
    queryFn: () => unwrap<AccountResponse[]>(api.GET("/api/v1/finance/accounts")),
  });
  const budget = useQuery({
    queryKey: ["procurement", "budget-availability", costCentre, accountCode],
    enabled: costCentre.trim().length > 0 && accountCode.length > 0,
    queryFn: () =>
      unwrap<BudgetAvailabilityResponse>(
        api.GET("/api/v1/procurement/budget-availability", {
          params: { query: { costCentre: costCentre.trim(), accountCode } },
        }),
      ),
  });

  const itemMap = new Map((items.data ?? []).map((item) => [item.id, item]));
  const total = lines.reduce((sum, line) => sum + (Number(line.quantity) || 0) * (Number(line.unitPrice) || 0), 0);

  function updateLine(key: number, patch: Partial<LineDraft>) {
    setLines((current) => current.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  }

  async function submit() {
    if (!title.trim()) {
      setError("Title is required.");
      return;
    }
    const payloadLines = lines
      .filter((line) => line.itemId)
      .map((line) => ({ itemId: line.itemId, quantity: Number(line.quantity), unitPrice: Number(line.unitPrice) }));
    if (payloadLines.length === 0) {
      setError("Add at least one line with an item.");
      return;
    }
    if (payloadLines.some((line) => !Number.isFinite(line.quantity) || line.quantity <= 0 || !Number.isFinite(line.unitPrice) || line.unitPrice < 0)) {
      setError("Every line needs a positive quantity and a non-negative unit price.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<PurchaseRequestResponse>(
        api.POST("/api/v1/procurement/purchase-requests", {
          body: {
            title: title.trim(),
            costCentre: costCentre.trim().toUpperCase(),
            accountCode,
            justification: justification.trim() || null,
            attachmentName: attachmentName.trim() || null,
            lines: payloadLines,
          },
        }),
      );
      onDone(`Requisition ${created.prNo} created as draft for ${money(created.totalAmount)}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New purchase requisition"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Creating…" : "Create draft"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Title</span>
          <TextInput value={title} onChange={(event) => setTitle(event.target.value)} placeholder="e.g. Fiber optics for site upgrade" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Cost centre</span>
          <TextInput value={costCentre} onChange={(event) => setCostCentre(event.target.value.toUpperCase())} placeholder="CC-OPS" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Expense account</span>
          <Select value={accountCode} onChange={(event) => setAccountCode(event.target.value)}>
            {(accounts.data ?? []).map((account) => (
              <option key={account.id} value={account.code}>
                {account.code} · {account.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Justification</span>
          <TextArea rows={2} value={justification} onChange={(event) => setJustification(event.target.value)} placeholder="Why this purchase is needed" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Attachment reference (can also be added before submitting)</span>
          <TextInput value={attachmentName} onChange={(event) => setAttachmentName(event.target.value)} placeholder="e.g. supplier-quote.pdf" />
        </label>
      </div>

      {budget.data && (
        <div className={`rounded-xl border p-3 text-xs ${budget.data.hasBudget && num(budget.data.available) >= total ? "border-line bg-paper/60" : "border-warn/40 bg-warn-soft/40"}`}>
          {budget.data.hasBudget ? (
            <div className="flex flex-wrap gap-x-5 gap-y-1">
              <span>
                Budget <strong className="font-mono">{money(budget.data.budgetAmount)}</strong>
              </span>
              <span>
                Actual <strong className="font-mono">{money(budget.data.actual)}</strong>
              </span>
              <span>
                Committed <strong className="font-mono">{money(budget.data.committed)}</strong>
              </span>
              <span>
                Available <strong className="font-mono">{money(budget.data.available)}</strong>
              </span>
              {total > num(budget.data.available) && <span className="font-semibold text-warn">Request total exceeds available budget.</span>}
            </div>
          ) : (
            <span className="text-warn">No budget configured for {budget.data.costCentre} / {budget.data.accountCode}.</span>
          )}
        </div>
      )}

      <div className="space-y-2">
        <div className="flex items-center justify-between">
          <span className="text-sm font-semibold">Lines</span>
          <Button
            size="sm"
            variant="secondary"
            onClick={() => {
              setLines((current) => [...current, { key: nextKey, itemId: "", quantity: "1", unitPrice: "" }]);
              setNextKey((key) => key + 1);
            }}
          >
            Add line
          </Button>
        </div>
        {lines.map((line) => (
          <div key={line.key} className="grid gap-2 rounded-xl border border-line p-2.5 sm:grid-cols-[1fr_84px_110px_36px]">
            <Select
              value={line.itemId}
              aria-label="Line item"
              onChange={(event) => {
                const item = itemMap.get(event.target.value);
                updateLine(line.key, {
                  itemId: event.target.value,
                  unitPrice: line.unitPrice === "" && item ? String(item.standardCost) : line.unitPrice,
                });
              }}
            >
              <option value="">Select item…</option>
              {(items.data ?? []).map((item) => (
                <option key={item.id} value={item.id}>
                  {item.code} · {item.name}
                </option>
              ))}
            </Select>
            <TextInput
              type="number"
              min="0.01"
              step="0.01"
              placeholder="Qty"
              aria-label="Quantity"
              value={line.quantity}
              onChange={(event) => updateLine(line.key, { quantity: event.target.value })}
            />
            <TextInput
              type="number"
              min="0"
              step="0.01"
              placeholder="Unit price"
              aria-label="Unit price"
              value={line.unitPrice}
              onChange={(event) => updateLine(line.key, { unitPrice: event.target.value })}
            />
            <Button
              variant="ghost"
              size="sm"
              aria-label="Remove line"
              disabled={lines.length === 1}
              onClick={() => setLines((current) => current.filter((entry) => entry.key !== line.key))}
            >
              ✕
            </Button>
          </div>
        ))}
        <div className="text-right text-sm font-semibold">Total {money(total)}</div>
      </div>
      <p className="text-xs text-muted">
        Submission requires an attachment, checks available budget, and starts the purchase-requisition approval workflow. Requests ≥ 10,000 add a
        finance approval step.
      </p>
      <ErrorText message={error} />
    </Modal>
  );
}

function CreatePoModal({
  request,
  onClose,
  onDone,
}: {
  request: PurchaseRequestResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [vendorId, setVendorId] = useState("");
  const [currency, setCurrency] = useState("USD");
  const [incoterms, setIncoterms] = useState("CIF");
  const [lcReference, setLcReference] = useState("");
  const [expectedDate, setExpectedDate] = useState(todayIso());
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const vendors = useQuery({
    queryKey: ["procurement", "vendors"],
    queryFn: () => unwrap<VendorResponse[]>(api.GET("/api/v1/procurement/vendors")),
  });

  async function submit() {
    if (!vendorId) {
      setError("Select a vendor.");
      return;
    }
    if (currency.trim().length !== 3) {
      setError("Currency must be a 3-letter code.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<PurchaseOrderResponse>(
        api.POST("/api/v1/procurement/purchase-orders", {
          body: {
            prId: request.id,
            vendorId,
            currency: currency.trim().toUpperCase(),
            incoterms: incoterms.trim() || null,
            lcReference: lcReference.trim() || null,
            expectedDate: expectedDate || null,
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(`Purchase order ${created.poNo} created as draft for ${money(created.totalAmount)}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Create purchase order - ${request.prNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Creating…" : "Create PO"}
          </Button>
        </>
      }
    >
      <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
        <div className="font-medium">{request.title}</div>
        <div className="mt-1 text-xs text-muted">
          {request.lines.length} line(s) · Total {money(request.totalAmount)} · {request.costCentre} / {request.accountCode}
        </div>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Vendor</span>
          <Select value={vendorId} onChange={(event) => setVendorId(event.target.value)}>
            <option value="">Select vendor…</option>
            {(vendors.data ?? []).map((vendor) => (
              <option key={vendor.id} value={vendor.id} disabled={vendor.isBlacklisted}>
                {vendor.code} · {vendor.name}
                {vendor.isBlacklisted ? " (blacklisted)" : ""}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Currency</span>
          <TextInput value={currency} onChange={(event) => setCurrency(event.target.value.toUpperCase())} maxLength={3} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Incoterms</span>
          <TextInput value={incoterms} onChange={(event) => setIncoterms(event.target.value.toUpperCase())} placeholder="CIF / FOB / DDP" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">LC / payment reference</span>
          <TextInput value={lcReference} onChange={(event) => setLcReference(event.target.value)} placeholder="Optional letter of credit" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Expected delivery date</span>
          <TextInput type="date" value={expectedDate} onChange={(event) => setExpectedDate(event.target.value)} />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextArea rows={2} value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Delivery instructions" />
        </label>
      </div>
      <p className="text-xs text-muted">
        The PO copies all requisition lines and locks the requisition as converted. After approval, the pre-audit gate checks vendor status,
        budget and fiscal period before confirmation. <Link to="/procurement/purchase-orders" className="font-semibold text-teal">Open purchase orders →</Link>
      </p>
      <ErrorText message={error} />
    </Modal>
  );
}
