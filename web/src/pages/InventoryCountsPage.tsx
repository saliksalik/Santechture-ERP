import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type AccountResponse,
  type CycleCountResponse,
  type InventoryAlertResponse,
  type ItemResponse,
  type ReplenishmentSuggestion,
  type StockOnHandRow,
  type WarehouseNode,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { flattenLocations } from "../lib/inventory";
import { dateOnly, humanize, money, num, qty, statusTone } from "../lib/ops";

type Tab = "counts" | "replenishment" | "alerts";

export function InventoryCountsPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("inventory.stock.read")) {
    return <NoAccess permission="inventory.stock.read" />;
  }
  return <CountsContent />;
}

function CountsContent() {
  const { hasPermission } = useAuth();
  const canCount = hasPermission("inventory.count.manage");
  const canApprove = hasPermission("inventory.count.approve");
  const canRaisePr = hasPermission("procurement.pr.create");
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<Tab>("counts");

  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });
  const counts = useQuery({
    queryKey: ["inventory", "cycle-counts"],
    queryFn: () => unwrap<CycleCountResponse[]>(api.GET("/api/v1/inventory/cycle-counts")),
  });
  const replenishment = useQuery({
    queryKey: ["inventory", "replenishment"],
    enabled: tab === "replenishment",
    queryFn: () => unwrap<ReplenishmentSuggestion[]>(api.GET("/api/v1/inventory/replenishment")),
  });
  const [alertType, setAlertType] = useState("");
  const alerts = useQuery({
    queryKey: ["inventory", "alerts", alertType],
    enabled: tab === "alerts",
    queryFn: () =>
      unwrap<InventoryAlertResponse[]>(
        api.GET("/api/v1/inventory/alerts", { params: { query: alertType ? { type: alertType } : {} } }),
      ),
  });

  const { stores, bins } = flattenLocations(locations.data);

  // Cycle count form
  const [countItemId, setCountItemId] = useState("");
  const [countStoreId, setCountStoreId] = useState("");
  const [countBinId, setCountBinId] = useState("");
  const [countBatchKey, setCountBatchKey] = useState("");
  const [countedQty, setCountedQty] = useState("");
  const [countBusy, setCountBusy] = useState(false);
  const [countError, setCountError] = useState<string | null>(null);
  const [countSuccess, setCountSuccess] = useState<string | null>(null);
  const [approveTarget, setApproveTarget] = useState<CycleCountResponse | null>(null);
  const [approveReason, setApproveReason] = useState("");
  const [approveBusy, setApproveBusy] = useState(false);
  const [approveError, setApproveError] = useState<string | null>(null);

  // Replenishment -> draft PR
  const [prTarget, setPrTarget] = useState<ReplenishmentSuggestion | null>(null);
  const [prCostCentre, setPrCostCentre] = useState("CC-OPS");
  const [prAccountCode, setPrAccountCode] = useState("6100");
  const [prBusy, setPrBusy] = useState(false);
  const [prError, setPrError] = useState<string | null>(null);
  const [prSuccess, setPrSuccess] = useState<{ message: string; prNo: string } | null>(null);

  const countBins = bins.filter((bin) => bin.storeId === countStoreId);
  const batchStock = useQuery({
    queryKey: ["inventory", "stock", "count", countItemId, countStoreId],
    enabled: Boolean(countItemId && countStoreId),
    queryFn: () =>
      unwrap<StockOnHandRow[]>(
        api.GET("/api/v1/inventory/stock", {
          params: { query: { itemId: countItemId, storeId: countStoreId, status: "unrestricted" } },
        }),
      ),
  });
  const batchOptions = Array.from(
    new Map(
      (batchStock.data ?? [])
        .filter((row) => row.batchId && row.batchNo)
        .map((row) => [row.batchId as string, { id: row.batchId as string, label: `${row.batchNo} · ${row.binCode} · on hand ${qty(row.quantity)}` }]),
    ).values(),
  );
  const accounts = useQuery({
    queryKey: ["finance", "accounts"],
    enabled: canRaisePr && tab === "replenishment",
    queryFn: () => unwrap<AccountResponse[]>(api.GET("/api/v1/finance/accounts")),
  });

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
  }

  async function createCount() {
    const parsedQty = Number(countedQty);
    if (!countItemId || !countStoreId || !countBinId || !Number.isFinite(parsedQty) || parsedQty < 0) {
      setCountError("Item, store, bin and a non-negative counted quantity are required.");
      return;
    }
    setCountBusy(true);
    setCountError(null);
    setCountSuccess(null);
    try {
      const result = await unwrap<CycleCountResponse[]>(
        api.POST("/api/v1/inventory/cycle-counts", {
          body: {
            itemId: countItemId,
            storeId: countStoreId,
            binId: countBinId,
            batchId: countBatchKey || null,
            countedQuantity: parsedQty,
          },
        }),
      );
      const created = result[0];
      setCountSuccess(
        created
          ? `Count ${created.countNo} recorded: system ${qty(created.systemQuantity)}, counted ${qty(created.countedQuantity)}, variance ${qty(created.variance)}.`
          : "Cycle count recorded.",
      );
      setCountedQty("");
      refresh();
    } catch (caught) {
      setCountError(errorMessage(caught));
    } finally {
      setCountBusy(false);
    }
  }

  async function approveCount() {
    if (!approveTarget) {
      return;
    }
    setApproveBusy(true);
    setApproveError(null);
    try {
      await unwrap<CycleCountResponse[]>(
        api.POST("/api/v1/inventory/cycle-counts/{id}/approve-adjustment", {
          params: { path: { id: approveTarget.id } },
          body: { reason: approveReason.trim() || null },
        }),
      );
      setApproveTarget(null);
      setApproveReason("");
      refresh();
    } catch (caught) {
      setApproveError(errorMessage(caught));
    } finally {
      setApproveBusy(false);
    }
  }

  async function raiseReplenishmentPr() {
    if (!prTarget) {
      return;
    }
    setPrBusy(true);
    setPrError(null);
    setPrSuccess(null);
    try {
      const created = await unwrap(
        api.POST("/api/v1/procurement/purchase-requests/from-replenishment", {
          body: { costCentre: prCostCentre.trim(), accountCode: prAccountCode, itemIds: [prTarget.itemId] },
        }),
      );
      setPrSuccess({
        message: `Draft requisition ${created.prNo} created for ${created.lines.length} line(s). Attach a supplier quote and submit it from Requisitions.`,
        prNo: created.prNo,
      });
      setPrTarget(null);
      refresh();
    } catch (caught) {
      setPrError(errorMessage(caught));
    } finally {
      setPrBusy(false);
    }
  }

  const tabs: { id: Tab; label: string }[] = [
    { id: "counts", label: "Cycle counts" },
    { id: "replenishment", label: "Replenishment" },
    { id: "alerts", label: "Alerts" },
  ];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Cycle Counts & Replenishment"
        subtitle="Physical count adjustments with independent approval, min/expiry/slow alerts and requisition suggestions"
        actions={
          <div className="flex rounded-xl border border-line bg-card p-1">
            {tabs.map((entry) => (
              <button
                key={entry.id}
                type="button"
                onClick={() => setTab(entry.id)}
                className={`rounded-lg px-3 py-1.5 text-xs font-semibold transition ${tab === entry.id ? "bg-teal text-white" : "text-ink-2 hover:bg-teal-soft hover:text-teal"}`}
              >
                {entry.label}
              </button>
            ))}
          </div>
        }
      />

      {tab === "counts" && (
        <div className="grid gap-5 xl:grid-cols-[340px_1fr]">
          {canCount && (
            <Card title="Record a cycle count">
              <div className="space-y-3">
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Item</span>
                  <Select
                    value={countItemId}
                    onChange={(event) => {
                      setCountItemId(event.target.value);
                      setCountBatchKey("");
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
                <div className="grid grid-cols-2 gap-2">
                  <label className="block text-sm">
                    <span className="mb-1 block text-ink-2">Store</span>
                    <Select
                      value={countStoreId}
                      onChange={(event) => {
                        setCountStoreId(event.target.value);
                        setCountBinId("");
                        setCountBatchKey("");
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
                    <span className="mb-1 block text-ink-2">Bin</span>
                    <Select value={countBinId} onChange={(event) => setCountBinId(event.target.value)}>
                      <option value="">Select…</option>
                      {countBins.map((bin) => (
                        <option key={bin.id} value={bin.id}>
                          {bin.code}
                        </option>
                      ))}
                    </Select>
                  </label>
                </div>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Batch (optional)</span>
                  <Select value={countBatchKey} onChange={(event) => setCountBatchKey(event.target.value)} disabled={batchOptions.length === 0}>
                    <option value="">{batchOptions.length === 0 ? "No batched stock in this store" : "All batches in bin"}</option>
                    {batchOptions.map((batch) => (
                      <option key={batch.id} value={batch.id}>
                        {batch.label}
                      </option>
                    ))}
                  </Select>
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Counted quantity</span>
                  <TextInput type="number" min="0" step="0.01" value={countedQty} onChange={(event) => setCountedQty(event.target.value)} placeholder="Physical count" />
                </label>
                <p className="text-xs text-muted">
                  System quantity is captured from the ledger at count time. Adjustments post Dr/Cr 5200 Inventory Adjustments against 1300 and must
                  be approved by a different user.
                </p>
                <ErrorText message={countError} />
                <SuccessText message={countSuccess} />
                <Button onClick={() => void createCount()} disabled={countBusy} className="w-full">
                  {countBusy ? "Recording…" : "Record count"}
                </Button>
              </div>
            </Card>
          )}
          <Card title="Cycle counts">
            {counts.isLoading && <LoadingText />}
            {counts.isError && <ErrorText message={errorMessage(counts.error)} />}
            {counts.data && (
              <Table>
                <THead>
                  <Th>Count</Th>
                  <Th>Item</Th>
                  <Th>Location</Th>
                  <Th>Batch</Th>
                  <Th className="text-right">System</Th>
                  <Th className="text-right">Counted</Th>
                  <Th className="text-right">Variance</Th>
                  <Th>Status</Th>
                  <Th>Reason</Th>
                  <Th />
                </THead>
                <TBody>
                  {counts.data.length === 0 && <EmptyRow colSpan={10} message="No cycle counts recorded yet." />}
                  {counts.data.map((count) => (
                    <Tr key={count.id}>
                      <Td className="font-mono text-xs font-semibold">{count.countNo}</Td>
                      <Td>
                        <div className="font-mono text-xs text-muted">{count.itemCode}</div>
                        <div className="text-xs">{count.itemName}</div>
                      </Td>
                      <Td className="font-mono text-xs">
                        {count.storeCode}/{count.binCode}
                      </Td>
                      <Td className="font-mono text-xs">{count.batchNo ?? "-"}</Td>
                      <Td className="text-right font-mono">{qty(count.systemQuantity)}</Td>
                      <Td className="text-right font-mono">{qty(count.countedQuantity)}</Td>
                      <Td className={`text-right font-mono ${num(count.variance) < 0 ? "text-danger" : num(count.variance) > 0 ? "text-success" : ""}`}>
                        {num(count.variance) > 0 ? "+" : ""}
                        {qty(count.variance)}
                      </Td>
                      <Td>
                        <Badge tone={statusTone(count.status)}>{humanize(count.status)}</Badge>
                      </Td>
                      <Td className="max-w-[160px] truncate text-xs text-muted">{count.reason ?? "-"}</Td>
                      <Td>
                        {canApprove && count.status === "counted" && (
                          <Button
                            size="sm"
                            onClick={() => {
                              setApproveTarget(count);
                              setApproveReason("");
                              setApproveError(null);
                            }}
                          >
                            Approve adjustment
                          </Button>
                        )}
                      </Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
            )}
          </Card>
        </div>
      )}

      {tab === "replenishment" && (
        <Card title="Replenishment suggestions">
          {prSuccess && (
            <div className="mb-4">
              <SuccessText message={prSuccess.message} />
              <Link to="/procurement/requisitions" className="mt-1 inline-block text-xs font-semibold text-teal hover:text-teal-2">
                Open requisitions to attach the quote and submit →
              </Link>
            </div>
          )}
          {replenishment.isLoading && <LoadingText />}
          {replenishment.isError && <ErrorText message={errorMessage(replenishment.error)} />}
          {replenishment.data && (
            <Table>
              <THead>
                <Th>Item</Th>
                <Th className="text-right">On hand</Th>
                <Th className="text-right">Min</Th>
                <Th className="text-right">Safety</Th>
                <Th className="text-right">Max</Th>
                <Th className="text-right">Suggested qty</Th>
                <Th className="text-right">Est. cost</Th>
                <Th />
              </THead>
              <TBody>
                {replenishment.data.length === 0 && <EmptyRow colSpan={8} message="All items are above their minimum stock levels." />}
                {replenishment.data.map((suggestion) => (
                  <Tr key={suggestion.itemId}>
                    <Td>
                      <div className="font-mono text-xs text-muted">{suggestion.itemCode}</div>
                      <div className="font-medium">{suggestion.itemName}</div>
                    </Td>
                    <Td className="text-right font-mono">{qty(suggestion.onHand)}</Td>
                    <Td className="text-right font-mono">{qty(suggestion.minStock)}</Td>
                    <Td className="text-right font-mono">{qty(suggestion.safetyStock)}</Td>
                    <Td className="text-right font-mono">{qty(suggestion.maxStock)}</Td>
                    <Td className="text-right font-mono font-semibold">
                      {qty(suggestion.suggestedQuantity)} <span className="text-xs font-normal text-muted">{suggestion.uom}</span>
                    </Td>
                    <Td className="text-right font-mono">{money(suggestion.estimatedCost)}</Td>
                    <Td>
                      {canRaisePr && (
                        <Button
                          size="sm"
                          variant="secondary"
                          onClick={() => {
                            setPrTarget(suggestion);
                            setPrError(null);
                            setPrSuccess(null);
                          }}
                        >
                          Create draft PR
                        </Button>
                      )}
                    </Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
          <p className="mt-3 text-xs text-muted">
            Suggested quantity brings unrestricted stock up to the item's maximum level when on-hand is at or below the minimum reorder point.
          </p>
        </Card>
      )}

      {tab === "alerts" && (
        <Card title="Inventory alerts">
          <div className="mb-4 flex flex-wrap gap-2">
            {[
              { value: "", label: "All alerts" },
              { value: "min", label: "Minimum stock" },
              { value: "expiry", label: "Expiry" },
              { value: "slow", label: "Slow moving" },
            ].map((option) => (
              <button
                key={option.value}
                type="button"
                onClick={() => setAlertType(option.value)}
                className={`rounded-lg border px-3 py-1.5 text-xs font-semibold transition ${alertType === option.value ? "border-teal bg-teal-soft text-teal" : "border-line text-ink-2 hover:bg-paper"}`}
              >
                {option.label}
              </button>
            ))}
          </div>
          {alerts.isLoading && <LoadingText />}
          {alerts.isError && <ErrorText message={errorMessage(alerts.error)} />}
          {alerts.data && (
            <Table>
              <THead>
                <Th>Severity</Th>
                <Th>Type</Th>
                <Th>Item</Th>
                <Th>Batch / Store</Th>
                <Th>Message</Th>
                <Th className="text-right">Qty</Th>
                <Th>Expiry</Th>
              </THead>
              <TBody>
                {alerts.data.length === 0 && <EmptyRow colSpan={7} message="No inventory alerts right now." />}
                {alerts.data.map((alert, index) => (
                  <Tr key={`${alert.type}-${alert.itemId}-${alert.batchNo ?? "none"}-${index}`}>
                    <Td>
                      <Badge tone={alert.severity === "critical" ? "bad" : "warn"}>{humanize(alert.severity)}</Badge>
                    </Td>
                    <Td>
                      <Badge>{humanize(alert.type)}</Badge>
                    </Td>
                    <Td>
                      <div className="font-mono text-xs text-muted">{alert.itemCode}</div>
                      <div className="text-xs">{alert.itemName}</div>
                    </Td>
                    <Td className="font-mono text-xs">
                      {alert.batchNo ?? "-"} / {alert.storeCode ?? "-"}
                    </Td>
                    <Td className="text-xs">{alert.message}</Td>
                    <Td className="text-right font-mono">{qty(alert.quantity)}</Td>
                    <Td className="text-xs">{alert.expiryDate ? dateOnly(alert.expiryDate) : "-"}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
        </Card>
      )}

      <Modal
        open={approveTarget !== null}
        title={`Approve count adjustment${approveTarget ? ` - ${approveTarget.countNo}` : ""}`}
        onClose={() => setApproveTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setApproveTarget(null)}>
              Cancel
            </Button>
            <Button onClick={() => void approveCount()} disabled={approveBusy}>
              {approveBusy ? "Posting…" : "Approve & adjust"}
            </Button>
          </>
        }
      >
        {approveTarget && (
          <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
            <div className="font-medium">
              {approveTarget.itemCode} · {approveTarget.itemName}
            </div>
            <div className="mt-1 text-xs text-muted">
              {approveTarget.storeCode}/{approveTarget.binCode} · Batch {approveTarget.batchNo ?? "-"} · System {qty(approveTarget.systemQuantity)} → Counted{" "}
              {qty(approveTarget.countedQuantity)} (variance {num(approveTarget.variance) > 0 ? "+" : ""}
              {qty(approveTarget.variance)})
            </div>
          </div>
        )}
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Reason (optional)</span>
          <TextInput value={approveReason} onChange={(event) => setApproveReason(event.target.value)} placeholder="e.g. Shrink confirmed by supervisor" />
        </label>
        <ErrorText message={approveError} />
      </Modal>

      <Modal
        open={prTarget !== null}
        title="Create draft requisition from replenishment"
        onClose={() => setPrTarget(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setPrTarget(null)}>
              Cancel
            </Button>
            <Button onClick={() => void raiseReplenishmentPr()} disabled={prBusy}>
              {prBusy ? "Creating…" : "Create draft PR"}
            </Button>
          </>
        }
      >
        {prTarget && (
          <div className="rounded-xl border border-line bg-paper/60 p-3 text-sm">
            <div className="font-medium">
              {prTarget.itemCode} · {prTarget.itemName}
            </div>
            <div className="mt-1 text-xs text-muted">
              Suggested {qty(prTarget.suggestedQuantity)} {prTarget.uom} at standard cost {money(num(prTarget.estimatedCost) / Math.max(1, num(prTarget.suggestedQuantity)))} ·
              Estimated total {money(prTarget.estimatedCost)}
            </div>
          </div>
        )}
        <div className="grid gap-3 sm:grid-cols-2">
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Cost centre</span>
            <TextInput value={prCostCentre} onChange={(event) => setPrCostCentre(event.target.value.toUpperCase())} />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Expense account</span>
            <Select value={prAccountCode} onChange={(event) => setPrAccountCode(event.target.value)}>
              {(accounts.data ?? [])
                .filter((account) => account.isActive)
                .map((account) => (
                  <option key={account.id} value={account.code}>
                    {account.code} · {account.name}
                  </option>
                ))}
            </Select>
          </label>
        </div>
        <p className="text-xs text-muted">
          The draft uses each item's standard cost. Submit checks budget availability and routes through the purchase-requisition workflow; an
          attachment is required before submitting.
        </p>
        <ErrorText message={prError} />
      </Modal>
    </div>
  );
}
