import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, SuccessText, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type VendorResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";

export function ProcurementVendorsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("procurement.vendor.read") ||
    hasPermission("procurement.vendor.manage") ||
    hasPermission("procurement.po.create") ||
    hasPermission("procurement.grn.post") ||
    hasPermission("procurement.invoice.capture") ||
    hasPermission("finance.payment.propose");
  if (!allowed) {
    return <NoAccess permission="procurement.vendor.read" />;
  }
  return <VendorsContent />;
}

function VendorsContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("procurement.vendor.manage");
  const queryClient = useQueryClient();
  const [createOpen, setCreateOpen] = useState(false);
  const [blacklistTarget, setBlacklistTarget] = useState<VendorResponse | null>(null);
  const [blacklistReason, setBlacklistReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const vendors = useQuery({
    queryKey: ["procurement", "vendors"],
    queryFn: () => unwrap<VendorResponse[]>(api.GET("/api/v1/procurement/vendors")),
  });

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["procurement", "vendors"] });
  }

  async function setBlacklist(vendor: VendorResponse, isBlacklisted: boolean, reason: string | null) {
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<VendorResponse>(
        api.POST("/api/v1/procurement/vendors/{id}/blacklist", {
          params: { path: { id: vendor.id } },
          body: { isBlacklisted, reason },
        }),
      );
      setSuccess(updated.isBlacklisted ? `${updated.code} blacklisted: ${updated.blacklistReason}` : `${updated.code} removed from blacklist.`);
      setBlacklistTarget(null);
      setBlacklistReason("");
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Vendors"
        subtitle="Vendor master with blacklist controls enforced at purchase order creation and confirmation"
        actions={canManage ? <Button onClick={() => setCreateOpen(true)}>New vendor</Button> : undefined}
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        {vendors.isLoading && <LoadingText />}
        {vendors.isError && <ErrorText message={errorMessage(vendors.error)} />}
        {vendors.data && (
          <Table>
            <THead>
              <Th>Code</Th>
              <Th>Name</Th>
              <Th>Category</Th>
              <Th>Tax number</Th>
              <Th>Contact</Th>
              <Th>Status</Th>
              {canManage && <Th />}
            </THead>
            <TBody>
              {vendors.data.length === 0 && <EmptyRow colSpan={canManage ? 7 : 6} message="No vendors registered yet." />}
              {vendors.data.map((vendor) => (
                <Tr key={vendor.id}>
                  <Td className="font-mono text-xs font-semibold">{vendor.code}</Td>
                  <Td className="font-medium">{vendor.name}</Td>
                  <Td>
                    <Badge>{vendor.category ?? "general"}</Badge>
                  </Td>
                  <Td className="font-mono text-xs">{vendor.taxNumber ?? "-"}</Td>
                  <Td className="text-xs">
                    <div>{vendor.email ?? "-"}</div>
                    <div className="text-muted">{vendor.phone ?? ""}</div>
                  </Td>
                  <Td>
                    <div className="flex flex-wrap items-center gap-1.5">
                      {vendor.isBlacklisted ? <Badge tone="bad">Blacklisted</Badge> : <Badge tone="good">Active</Badge>}
                    </div>
                    {vendor.isBlacklisted && vendor.blacklistReason && <div className="mt-1 max-w-[220px] text-[11px] text-danger">{vendor.blacklistReason}</div>}
                  </Td>
                  {canManage && (
                    <Td>
                      {vendor.isBlacklisted ? (
                        <Button size="sm" variant="secondary" onClick={() => void setBlacklist(vendor, false, null)} disabled={busy}>
                          Remove blacklist
                        </Button>
                      ) : (
                        <Button
                          size="sm"
                          variant="danger"
                          onClick={() => {
                            setBlacklistTarget(vendor);
                            setBlacklistReason("");
                          }}
                        >
                          Blacklist
                        </Button>
                      )}
                    </Td>
                  )}
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {createOpen && (
        <NewVendorModal
          onClose={() => setCreateOpen(false)}
          onDone={(message) => {
            setCreateOpen(false);
            setSuccess(message);
            setError(null);
            refresh();
          }}
        />
      )}

      <Modal
        open={blacklistTarget !== null}
        title={`Blacklist vendor${blacklistTarget ? ` - ${blacklistTarget.code}` : ""}`}
        onClose={() => setBlacklistTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setBlacklistTarget(null)}>
              Cancel
            </Button>
            <Button
              variant="danger"
              disabled={busy}
              onClick={() => {
                if (blacklistTarget) {
                  void setBlacklist(blacklistTarget, true, blacklistReason.trim());
                }
              }}
            >
              {busy ? "Saving…" : "Blacklist vendor"}
            </Button>
          </>
        }
      >
        <p className="text-sm text-ink-2">
          A blacklisted vendor cannot be used on new purchase orders and fails the pre-audit gate at PO confirmation. A reason is mandatory.
        </p>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Reason</span>
          <TextInput value={blacklistReason} onChange={(event) => setBlacklistReason(event.target.value)} placeholder="e.g. Compliance hold pending review" />
        </label>
        <ErrorText message={error} />
      </Modal>
    </div>
  );
}

function NewVendorModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [taxNumber, setTaxNumber] = useState("");
  const [category, setCategory] = useState("");
  const [email, setEmail] = useState("");
  const [phone, setPhone] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!code.trim() || !name.trim()) {
      setError("Vendor code and name are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<VendorResponse>(
        api.POST("/api/v1/procurement/vendors", {
          body: {
            code: code.trim(),
            name: name.trim(),
            taxNumber: taxNumber.trim() || null,
            category: category.trim() || null,
            email: email.trim() || null,
            phone: phone.trim() || null,
          },
        }),
      );
      onDone(`Vendor ${created.code} · ${created.name} registered.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New vendor"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Create vendor"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Vendor code</span>
          <TextInput value={code} onChange={(event) => setCode(event.target.value.toUpperCase())} placeholder="V-4000" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Category</span>
          <TextInput value={category} onChange={(event) => setCategory(event.target.value)} placeholder="materials" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="Legal vendor name" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Tax number</span>
          <TextInput value={taxNumber} onChange={(event) => setTaxNumber(event.target.value)} placeholder="TRN-…" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Phone</span>
          <TextInput value={phone} onChange={(event) => setPhone(event.target.value)} placeholder="+971-4-…" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Email</span>
          <TextInput type="email" value={email} onChange={(event) => setEmail(event.target.value)} placeholder="billing@vendor.local" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}
