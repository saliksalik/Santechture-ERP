import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type InventoryAlertResponse,
  type IssueStockResponse,
  type ItemResponse,
  type StockOnHandRow,
  type WarehouseNode,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { flattenLocations } from "../lib/inventory";
import { dateOnly, humanize, money, num, qty, statusTone } from "../lib/ops";

const stockStatuses = ["unrestricted", "qc_hold", "blocked", "rejected", "wip", "scrap"];

export function InventoryStockPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("inventory.stock.read")) {
    return <NoAccess permission="inventory.stock.read" />;
  }
  return <StockContent />;
}

function StockContent() {
  const { hasPermission } = useAuth();
  const canIssue = hasPermission("inventory.stock.issue");
  const queryClient = useQueryClient();
  const [itemFilter, setItemFilter] = useState("");
  const [storeFilter, setStoreFilter] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [issueOpen, setIssueOpen] = useState(false);
  const [statusRow, setStatusRow] = useState<StockOnHandRow | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });
  const stock = useQuery({
    queryKey: ["inventory", "stock", itemFilter, storeFilter, statusFilter],
    queryFn: () =>
      unwrap<StockOnHandRow[]>(
        api.GET("/api/v1/inventory/stock", {
          params: {
            query: {
              ...(itemFilter ? { itemId: itemFilter } : {}),
              ...(storeFilter ? { storeId: storeFilter } : {}),
              ...(statusFilter ? { status: statusFilter } : {}),
            },
          },
        }),
      ),
  });
  const alerts = useQuery({
    queryKey: ["inventory", "alerts"],
    queryFn: () => unwrap<InventoryAlertResponse[]>(api.GET("/api/v1/inventory/alerts")),
  });

  const { stores } = flattenLocations(locations.data);
  const rows = stock.data ?? [];
  const unrestricted = rows.filter((row) => row.status === "unrestricted");
  const qcHoldQty = rows.filter((row) => row.status === "qc_hold").reduce((sum, row) => sum + num(row.quantity), 0);
  const totalValue = unrestricted.reduce((sum, row) => sum + num(row.value), 0);
  const criticalAlerts = (alerts.data ?? []).filter((alert) => alert.severity === "critical").length;

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Stock On-hand"
        subtitle="Live balances derived from the append-only stock ledger - by item, store, bin, batch and status"
        actions={
          canIssue ? (
            <Button onClick={() => setIssueOpen(true)}>Issue stock</Button>
          ) : undefined
        }
      />
      {notice && <SuccessText message={notice} />}

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Stock lines" value={rows.length} hint={`${new Set(rows.map((row) => row.itemId)).size} item(s) with balance`} />
        <StatCard
          label="Unrestricted quantity"
          value={qty(unrestricted.reduce((sum, row) => sum + num(row.quantity), 0))}
          hint="Available to issue and transfer"
        />
        <StatCard label="Inventory value" value={money(totalValue)} hint="Includes landed cost allocations" />
        <StatCard
          label="Quality & alerts"
          value={
            <>
              {qty(qcHoldQty)} <span className="text-sm font-medium text-muted">on QC hold</span>
            </>
          }
          hint={`${criticalAlerts} critical alert(s) need attention`}
          hintTone={criticalAlerts > 0 ? "bad" : "muted"}
        />
      </div>

      <Card>
        <div className="mb-4 grid gap-2 sm:grid-cols-3 lg:grid-cols-[1fr_1fr_1fr_auto]">
          <Select value={itemFilter} onChange={(event) => setItemFilter(event.target.value)} aria-label="Filter by item">
            <option value="">All items</option>
            {(items.data ?? []).map((item) => (
              <option key={item.id} value={item.id}>
                {item.code} · {item.name}
              </option>
            ))}
          </Select>
          <Select value={storeFilter} onChange={(event) => setStoreFilter(event.target.value)} aria-label="Filter by store">
            <option value="">All stores</option>
            {stores.map((store) => (
              <option key={store.id} value={store.id}>
                {store.code} · {store.name}
              </option>
            ))}
          </Select>
          <Select value={statusFilter} onChange={(event) => setStatusFilter(event.target.value)} aria-label="Filter by status">
            <option value="">All statuses</option>
            {stockStatuses.map((status) => (
              <option key={status} value={status}>
                {humanize(status)}
              </option>
            ))}
          </Select>
          <Button
            variant="secondary"
            onClick={() => {
              setItemFilter("");
              setStoreFilter("");
              setStatusFilter("");
            }}
          >
            Clear filters
          </Button>
        </div>

        {stock.isLoading && <LoadingText />}
        {stock.isError && <ErrorText message={errorMessage(stock.error)} />}
        {stock.data && (
          <Table>
            <THead>
              <Th>Item</Th>
              <Th>Location</Th>
              <Th>Batch / Expiry</Th>
              <Th>Status</Th>
              <Th className="text-right">Quantity</Th>
              <Th className="text-right">Avg cost</Th>
              <Th className="text-right">Value</Th>
              {canIssue && <Th />}
            </THead>
            <TBody>
              {rows.length === 0 && <EmptyRow colSpan={canIssue ? 8 : 7} message="No stock matches these filters. Post a goods receipt to receive stock." />}
              {rows.map((row) => (
                <Tr key={`${row.itemId}-${row.storeId}-${row.binId}-${row.batchId ?? "nobatch"}-${row.status}`}>
                  <Td>
                    <div className="font-mono text-xs text-muted">{row.itemCode}</div>
                    <div className="font-medium">{row.itemName}</div>
                  </Td>
                  <Td>
                    <div className="font-mono text-xs">{row.storeCode}</div>
                    <div className="text-xs text-muted">
                      {row.binCode} · {row.storeName}
                    </div>
                  </Td>
                  <Td>
                    <div className="font-mono text-xs">{row.batchNo ?? "-"}</div>
                    <div className="text-xs text-muted">{row.expiryDate ? `Exp ${dateOnly(row.expiryDate)}` : "No expiry"}</div>
                  </Td>
                  <Td>
                    <Badge tone={statusTone(row.status)}>{humanize(row.status)}</Badge>
                  </Td>
                  <Td className={`text-right font-mono font-semibold ${num(row.quantity) < 0 ? "text-danger" : ""}`}>
                    {qty(row.quantity)} <span className="text-xs font-normal text-muted">{row.uom}</span>
                  </Td>
                  <Td className="text-right font-mono">{money(row.averageCost)}</Td>
                  <Td className="text-right font-mono">{money(row.value)}</Td>
                  {canIssue && (
                    <Td>
                      <button
                        type="button"
                        onClick={() => setStatusRow(row)}
                        className="text-xs font-semibold text-teal hover:text-teal-2"
                        disabled={num(row.quantity) <= 0}
                      >
                        Change status
                      </button>
                    </Td>
                  )}
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {issueOpen && (
        <IssueStockModal
          items={items.data ?? []}
          stores={stores}
          bins={flattenLocations(locations.data).bins}
          onClose={() => setIssueOpen(false)}
          onDone={(message) => {
            setIssueOpen(false);
            setNotice(message);
            refresh();
          }}
        />
      )}
      {statusRow && (
        <ChangeStatusModal
          row={statusRow}
          onClose={() => setStatusRow(null)}
          onDone={(message) => {
            setStatusRow(null);
            setNotice(message);
            refresh();
          }}
        />
      )}
    </div>
  );
}

function IssueStockModal({
  items,
  stores,
  bins,
  onClose,
  onDone,
}: {
  items: ItemResponse[];
  stores: { id: string; code: string; name: string }[];
  bins: { id: string; code: string; name: string; storeId: string }[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [itemId, setItemId] = useState(items[0]?.id ?? "");
  const [storeId, setStoreId] = useState(stores[0]?.id ?? "");
  const [binId, setBinId] = useState("");
  const [quantity, setQuantity] = useState("1");
  const [mode, setMode] = useState("fifo");
  const [costCentre, setCostCentre] = useState("CC-OPS");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const filteredBins = bins.filter((bin) => bin.storeId === storeId);

  async function submit() {
    const parsedQuantity = Number(quantity);
    if (!itemId || !storeId || !Number.isFinite(parsedQuantity) || parsedQuantity <= 0) {
      setError("Item, store and a positive quantity are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const result = await unwrap<IssueStockResponse>(
        api.POST("/api/v1/inventory/issues", {
          body: {
            itemId,
            storeId,
            binId: binId || null,
            quantity: parsedQuantity,
            mode,
            costCentre: costCentre.trim() || null,
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(`Issue ${result.issueNo} posted: ${result.lines.length} layer(s), total cost ${money(result.totalCost)}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="Issue stock"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Posting…" : "Post issue"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Item</span>
          <Select value={itemId} onChange={(event) => setItemId(event.target.value)}>
            {items.map((item) => (
              <option key={item.id} value={item.id}>
                {item.code} · {item.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Store</span>
          <Select
            value={storeId}
            onChange={(event) => {
              setStoreId(event.target.value);
              setBinId("");
            }}
          >
            {stores.map((store) => (
              <option key={store.id} value={store.id}>
                {store.code} · {store.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Bin (optional)</span>
          <Select value={binId} onChange={(event) => setBinId(event.target.value)}>
            <option value="">All bins in store</option>
            {filteredBins.map((bin) => (
              <option key={bin.id} value={bin.id}>
                {bin.code} · {bin.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Quantity</span>
          <TextInput type="number" min="0.01" step="0.01" value={quantity} onChange={(event) => setQuantity(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Costing method</span>
          <Select value={mode} onChange={(event) => setMode(event.target.value)}>
            <option value="fifo">FIFO - first in, first out</option>
            <option value="fefo">FEFO - earliest expiry first</option>
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Cost centre</span>
          <TextInput value={costCentre} onChange={(event) => setCostCentre(event.target.value.toUpperCase())} placeholder="CC-OPS" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="e.g. Site 42 consumption" />
        </label>
      </div>
      <p className="text-xs text-muted">
        Issues consume unrestricted layers and post Dr 5100 / Cr 1300 automatically. FIFO takes oldest receipts first; FEFO takes earliest expiry first.
      </p>
      <ErrorText message={error} />
    </Modal>
  );
}

function ChangeStatusModal({
  row,
  onClose,
  onDone,
}: {
  row: StockOnHandRow;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [toStatus, setToStatus] = useState(row.status === "unrestricted" ? "qc_hold" : "unrestricted");
  const [quantity, setQuantity] = useState(String(Math.max(1, num(row.quantity))));
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    const parsedQuantity = Number(quantity);
    if (!Number.isFinite(parsedQuantity) || parsedQuantity <= 0) {
      setError("Quantity must be greater than zero.");
      return;
    }
    if (!reason.trim()) {
      setError("A reason is required to change stock status.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await unwrap(
        api.POST("/api/v1/inventory/status-change", {
          body: {
            itemId: row.itemId,
            storeId: row.storeId,
            binId: row.binId,
            batchId: row.batchId ?? null,
            fromStatus: row.status,
            toStatus,
            quantity: parsedQuantity,
            reason: reason.trim(),
          },
        }),
      );
      onDone(`${row.itemCode} moved ${humanize(row.status)} → ${humanize(toStatus)} for ${qty(parsedQuantity)} ${row.uom}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Change status - ${row.itemCode}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Updating…" : "Change status"}
          </Button>
        </>
      }
    >
      <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
        <div className="font-medium">
          {row.itemCode} · {row.itemName}
        </div>
        <div className="mt-1 text-xs text-muted">
          {row.storeCode} / {row.binCode} · Batch {row.batchNo ?? "-"} · Current status {humanize(row.status)} · On hand {qty(row.quantity)} {row.uom}
        </div>
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">New status</span>
          <Select value={toStatus} onChange={(event) => setToStatus(event.target.value)}>
            {stockStatuses
              .filter((status) => status !== row.status)
              .map((status) => (
                <option key={status} value={status}>
                  {humanize(status)}
                </option>
              ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Quantity</span>
          <TextInput type="number" min="0.01" step="0.01" value={quantity} onChange={(event) => setQuantity(event.target.value)} />
        </label>
      </div>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Reason</span>
        <TextInput value={reason} onChange={(event) => setReason(event.target.value)} placeholder="e.g. Damaged cartons awaiting inspection" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}
