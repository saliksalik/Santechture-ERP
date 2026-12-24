import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type ItemResponse,
  type StockOnHandRow,
  type TransferResponse,
  type WarehouseNode,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { flattenLocations } from "../lib/inventory";
import { humanize, qty, statusTone } from "../lib/ops";

export function InventoryTransfersPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("inventory.stock.read")) {
    return <NoAccess permission="inventory.stock.read" />;
  }
  return <TransfersContent />;
}

function TransfersContent() {
  const { hasPermission } = useAuth();
  const canCreate = hasPermission("inventory.transfer.create");
  const canApprove = hasPermission("inventory.transfer.approve");
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [approvingId, setApprovingId] = useState<string | null>(null);

  const [itemId, setItemId] = useState("");
  const [batchKey, setBatchKey] = useState("");
  const [fromStoreId, setFromStoreId] = useState("");
  const [fromBinId, setFromBinId] = useState("");
  const [toStoreId, setToStoreId] = useState("");
  const [toBinId, setToBinId] = useState("");
  const [quantity, setQuantity] = useState("1");
  const [scanCode, setScanCode] = useState("");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);

  const transfers = useQuery({
    queryKey: ["inventory", "transfers"],
    queryFn: () => unwrap<TransferResponse[]>(api.GET("/api/v1/inventory/transfers")),
  });
  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });
  const sourceStock = useQuery({
    queryKey: ["inventory", "stock", "transfer", itemId, fromStoreId],
    enabled: Boolean(itemId && fromStoreId),
    queryFn: () =>
      unwrap<StockOnHandRow[]>(
        api.GET("/api/v1/inventory/stock", {
          params: { query: { itemId, storeId: fromStoreId, status: "unrestricted" } },
        }),
      ),
  });
  const { stores, bins } = flattenLocations(locations.data);
  const fromBins = bins.filter((bin) => bin.storeId === fromStoreId);
  const toBins = bins.filter((bin) => bin.storeId === toStoreId);
  const batchOptions = Array.from(
    new Map(
      (sourceStock.data ?? [])
        .filter((row) => row.batchId && row.batchNo)
        .map((row) => [row.batchId as string, { id: row.batchId as string, label: `${row.batchNo} · on hand ${qty(row.quantity)}`, available: row.quantity }]),
    ).values(),
  );
  const selectedBatch = batchKey ? batchOptions.find((batch) => batch.id === batchKey) : undefined;

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  async function createTransfer() {
    const parsedQuantity = Number(quantity);
    if (!itemId || !fromStoreId || !fromBinId || !toStoreId || !toBinId) {
      setError("Item, source and destination store/bin are required.");
      return;
    }
    if (!Number.isFinite(parsedQuantity) || parsedQuantity <= 0) {
      setError("Quantity must be greater than zero.");
      return;
    }
    if (!scanCode.trim()) {
      setError("Scan code is required - scan or type the item code or batch number.");
      return;
    }
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const created = await unwrap<TransferResponse>(
        api.POST("/api/v1/inventory/transfers", {
          body: {
            itemId,
            batchId: batchKey || null,
            fromStoreId,
            fromBinId,
            toStoreId,
            toBinId,
            quantity: parsedQuantity,
            scanCode: scanCode.trim(),
            reason: reason.trim() || null,
          },
        }),
      );
      setSuccess(`Transfer ${created.transferNo} created and awaiting approval (${qty(created.quantity)} · scan ${created.scanCode}).`);
      setQuantity("1");
      setScanCode("");
      setReason("");
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  async function approveTransfer(transfer: TransferResponse) {
    setApprovingId(transfer.id);
    setError(null);
    setSuccess(null);
    try {
      const approved = await unwrap<TransferResponse>(
        api.POST("/api/v1/inventory/transfers/{id}/approve", { params: { path: { id: transfer.id } } }),
      );
      setSuccess(`Transfer ${approved.transferNo} approved and posted to the stock ledger.`);
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setApprovingId(null);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Stock Transfers"
        subtitle="Two-step store-to-store transfers with scan validation and maker-checker approval"
      />

      <div className="grid gap-5 xl:grid-cols-[380px_1fr]">
        {canCreate && (
          <Card title="New transfer request">
            <div className="space-y-3">
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Item</span>
                <Select
                  value={itemId}
                  onChange={(event) => {
                    setItemId(event.target.value);
                    setBatchKey("");
                  }}
                >
                  <option value="">Select item…</option>
                  {(items.data ?? []).map((item) => (
                    <option key={item.id} value={item.id}>
                      {item.code} · {item.name}
                    </option>
                  ))}
                </Select>
              </label>
              <div className="grid gap-2 sm:grid-cols-2">
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">From store</span>
                  <Select
                    value={fromStoreId}
                    onChange={(event) => {
                      setFromStoreId(event.target.value);
                      setFromBinId("");
                      setBatchKey("");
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
                  <span className="mb-1 block text-ink-2">From bin</span>
                  <Select value={fromBinId} onChange={(event) => setFromBinId(event.target.value)}>
                    <option value="">Select…</option>
                    {fromBins.map((bin) => (
                      <option key={bin.id} value={bin.id}>
                        {bin.code}
                      </option>
                    ))}
                  </Select>
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">To store</span>
                  <Select
                    value={toStoreId}
                    onChange={(event) => {
                      setToStoreId(event.target.value);
                      setToBinId("");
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
                  <span className="mb-1 block text-ink-2">To bin</span>
                  <Select value={toBinId} onChange={(event) => setToBinId(event.target.value)}>
                    <option value="">Select…</option>
                    {toBins.map((bin) => (
                      <option key={bin.id} value={bin.id}>
                        {bin.code}
                      </option>
                    ))}
                  </Select>
                </label>
              </div>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Batch (optional)</span>
                <Select value={batchKey} onChange={(event) => setBatchKey(event.target.value)} disabled={batchOptions.length === 0}>
                  <option value="">{batchOptions.length === 0 ? "No batched stock in source store" : "Any / FIFO batch"}</option>
                  {batchOptions.map((batch) => (
                    <option key={batch.id} value={batch.id}>
                      {batch.label}
                    </option>
                  ))}
                </Select>
              </label>
              <div className="grid gap-2 sm:grid-cols-2">
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Quantity</span>
                  <TextInput type="number" min="0.01" step="0.01" value={quantity} onChange={(event) => setQuantity(event.target.value)} />
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Scan validation code</span>
                  <TextInput
                    value={scanCode}
                    onChange={(event) => setScanCode(event.target.value)}
                    placeholder={selectedBatch ? "Item or batch code" : "Item code e.g. ITM-1000"}
                  />
                </label>
              </div>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Reason</span>
                <TextInput value={reason} onChange={(event) => setReason(event.target.value)} placeholder="e.g. Field team replenishment" />
              </label>
              <p className="text-xs text-muted">
                Approvers must scan/enter the item code or batch number and cannot approve their own transfer. Balances move at the source layer
                cost.
              </p>
              <ErrorText message={error} />
              <SuccessText message={success} />
              <Button onClick={() => void createTransfer()} disabled={busy} className="w-full">
                {busy ? "Creating…" : "Create transfer request"}
              </Button>
            </div>
          </Card>
        )}

        <div className="space-y-3">
          {!canCreate && (
            <>
              <ErrorText message={error} />
              <SuccessText message={success} />
            </>
          )}
          <Card title="Transfer requests">
            {transfers.isLoading && <LoadingText />}
            {transfers.isError && <ErrorText message={errorMessage(transfers.error)} />}
            {transfers.data && (
              <Table>
                <THead>
                  <Th>Transfer</Th>
                  <Th>Item</Th>
                  <Th>From → To</Th>
                  <Th>Batch</Th>
                  <Th className="text-right">Qty</Th>
                  <Th>Scan</Th>
                  <Th>Status</Th>
                  <Th>Reason</Th>
                  <Th />
                </THead>
                <TBody>
                  {transfers.data.length === 0 && <EmptyRow colSpan={9} message="No transfers yet." />}
                  {transfers.data.map((transfer) => (
                    <Tr key={transfer.id}>
                      <Td>
                        <div className="font-mono text-xs font-semibold">{transfer.transferNo}</div>
                        <div className="text-[11px] text-muted">{formatDateTime(transfer.approvedAt)}</div>
                      </Td>
                      <Td>
                        <div className="font-mono text-xs text-muted">{transfer.itemCode}</div>
                        <div className="text-xs">{transfer.itemName}</div>
                      </Td>
                      <Td className="font-mono text-xs">
                        {transfer.fromStoreCode}/{transfer.fromBinCode} → {transfer.toStoreCode}/{transfer.toBinCode}
                      </Td>
                      <Td className="font-mono text-xs">{transfer.batchNo ?? "-"}</Td>
                      <Td className="text-right font-mono">{qty(transfer.quantity)}</Td>
                      <Td className="font-mono text-xs">{transfer.scanCode}</Td>
                      <Td>
                        <Badge tone={statusTone(transfer.status)}>{humanize(transfer.status)}</Badge>
                      </Td>
                      <Td className="max-w-[160px] truncate text-xs text-muted">{transfer.reason ?? "-"}</Td>
                      <Td>
                        {canApprove && transfer.status === "pending" && (
                          <Button size="sm" onClick={() => void approveTransfer(transfer)} disabled={approvingId === transfer.id}>
                            {approvingId === transfer.id ? "Approving…" : "Approve"}
                          </Button>
                        )}
                      </Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
            )}
          </Card>
          <p className="text-xs text-muted">Approving a transfer writes paired transfer-out / transfer-in ledger rows in one transaction at the source layer cost.</p>
        </div>
      </div>
    </div>
  );
}
