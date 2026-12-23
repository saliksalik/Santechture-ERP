import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type AssetResponse,
  type ItemResponse,
  type MaintenanceWorkOrderResponse,
  type PreventiveScheduleResponse,
  type RunPreventiveResponse,
  type WarehouseNode,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { flattenLocations, type BinOption, type StoreOption } from "../lib/inventory";
import { dateOnly, humanize, money, qty, statusTone, todayIso } from "../lib/ops";

export function MaintenanceBoardPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("maintenance.workorder.read") ||
    hasPermission("maintenance.workorder.manage") ||
    hasPermission("maintenance.asset.manage");
  if (!allowed) {
    return <NoAccess permission="maintenance.workorder.read" />;
  }
  return <BoardContent />;
}

function BoardContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("maintenance.workorder.manage");
  const canManageAssets = hasPermission("maintenance.asset.manage");
  const queryClient = useQueryClient();
  const [busyId, setBusyId] = useState<string | null>(null);
  const [pmBusy, setPmBusy] = useState(false);
  const [newOrderOpen, setNewOrderOpen] = useState(false);
  const [newScheduleOpen, setNewScheduleOpen] = useState(false);
  const [partOrder, setPartOrder] = useState<MaintenanceWorkOrderResponse | null>(null);
  const [completeOrder, setCompleteOrder] = useState<MaintenanceWorkOrderResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const workOrders = useQuery({
    queryKey: ["maintenance", "work-orders"],
    queryFn: () => unwrap<MaintenanceWorkOrderResponse[]>(api.GET("/api/v1/maintenance/work-orders")),
    refetchInterval: 20_000,
  });
  const assets = useQuery({
    queryKey: ["maintenance", "assets"],
    queryFn: () => unwrap<AssetResponse[]>(api.GET("/api/v1/maintenance/assets")),
  });
  const schedules = useQuery({
    queryKey: ["maintenance", "schedules"],
    queryFn: () => unwrap<PreventiveScheduleResponse[]>(api.GET("/api/v1/maintenance/preventive-schedules")),
  });
  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
    enabled: canManage,
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
    enabled: canManage,
  });

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["maintenance"] });
    void queryClient.invalidateQueries({ queryKey: ["inventory"] });
  }

  async function startWorkOrder(order: MaintenanceWorkOrderResponse) {
    setBusyId(order.id);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<MaintenanceWorkOrderResponse>(
        api.POST("/api/v1/maintenance/work-orders/{id}/start", { params: { path: { id: order.id } } }),
      );
      setSuccess(`Work order ${updated.workOrderNo} started — asset ${updated.assetCode} is now ${updated.type === "breakdown" ? "down" : "under maintenance"}.`);
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  async function closeWorkOrder(order: MaintenanceWorkOrderResponse) {
    setBusyId(order.id);
    setError(null);
    setSuccess(null);
    try {
      const updated = await unwrap<MaintenanceWorkOrderResponse>(
        api.POST("/api/v1/maintenance/work-orders/{id}/close", { params: { path: { id: order.id } } }),
      );
      setSuccess(`Work order ${updated.workOrderNo} closed.`);
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

  async function runPreventive() {
    setPmBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const result = await unwrap<RunPreventiveResponse>(api.POST("/api/v1/maintenance/preventive/run"));
      if (result.generatedCount === 0) {
        setSuccess("No preventive schedules are due today.");
      } else {
        setSuccess(
          `Generated ${result.generatedCount} preventive work order(s): ${result.generated.map((order) => order.workOrderNo).join(", ")}.`,
        );
      }
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setPmBusy(false);
    }
  }

  const orderList = workOrders.data ?? [];
  const scheduleList = schedules.data ?? [];
  const today = todayIso();
  const openCount = orderList.filter((order) => order.status === "open").length;
  const inProgressCount = orderList.filter((order) => order.status === "in_progress").length;
  const activeBreakdowns = orderList.filter(
    (order) => order.type === "breakdown" && (order.status === "open" || order.status === "in_progress"),
  ).length;
  const dueSchedules = scheduleList.filter((schedule) => schedule.isActive && dateOnly(schedule.nextDueAt) <= today).length;

  const { stores, bins } = flattenLocations(locations.data);

  return (
    <div className="space-y-5">
      <PageHeader
        title="Maintenance Board"
        subtitle="CMMS work-order board with spare-parts issue, breakdown RCA capture and preventive schedule generation"
        actions={
          <>
            {canManageAssets && (
              <Button variant="secondary" onClick={() => setNewScheduleOpen(true)}>
                New schedule
              </Button>
            )}
            {canManage && (
              <Button variant="secondary" onClick={() => void runPreventive()} disabled={pmBusy}>
                {pmBusy ? "Running…" : "Run due PM"}
              </Button>
            )}
            {canManage && <Button onClick={() => setNewOrderOpen(true)}>New work order</Button>}
          </>
        }
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Open work orders" value={String(openCount)} hint="Awaiting start" />
        <StatCard label="In progress" value={String(inProgressCount)} hint="Parts being issued / repairs underway" hintTone={inProgressCount > 0 ? "warn" : "muted"} />
        <StatCard label="Active breakdowns" value={String(activeBreakdowns)} hint="Open or in-progress breakdowns" hintTone={activeBreakdowns > 0 ? "bad" : "good"} />
        <StatCard label="PM due" value={String(dueSchedules)} hint="Active schedules due today or earlier" hintTone={dueSchedules > 0 ? "warn" : "good"} />
      </div>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Work orders</h2>
            <p className="mt-0.5 text-xs text-muted">Open → In Progress → Completed → Closed · breakdown closure requires failure code, cause code and RCA</p>
          </div>
          <Badge>{orderList.length} work order{orderList.length === 1 ? "" : "s"}</Badge>
        </div>
        {workOrders.isLoading && <LoadingText />}
        {workOrders.isError && <ErrorText message={errorMessage(workOrders.error)} />}
        {workOrders.data && (
          <Table>
            <THead>
              <Th>Work order</Th>
              <Th>Asset</Th>
              <Th>Type / priority</Th>
              <Th>Title</Th>
              <Th>Status</Th>
              <Th>Cost</Th>
              <Th>Actions</Th>
            </THead>
            <TBody>
              {orderList.length === 0 && <EmptyRow colSpan={7} message="No maintenance work orders yet." />}
              {orderList.map((order) => {
                const busy = busyId === order.id;
                const breakdown = order.type === "breakdown";
                return (
                  <Tr key={order.id}>
                    <Td>
                      <div className="font-mono text-xs font-semibold text-ink">{order.workOrderNo}</div>
                      <div className="mt-0.5 text-[11px] text-muted">
                        {humanize(order.source)} · {formatDateTime(order.createdAt)}
                      </div>
                    </Td>
                    <Td>
                      <div className="text-xs font-medium text-ink">{order.assetName}</div>
                      <div className="mt-0.5 font-mono text-[11px] text-muted">{order.assetCode}</div>
                    </Td>
                    <Td>
                      <Badge tone={breakdown ? "bad" : order.type === "preventive" ? "good" : "neutral"}>{humanize(order.type)}</Badge>
                      <div className="mt-1 text-[11px] text-muted">{humanize(order.priority)} priority</div>
                    </Td>
                    <Td className="max-w-[260px]">
                      <div className="text-xs font-medium text-ink">{order.title}</div>
                      {order.parts.length > 0 && (
                        <div className="mt-0.5 text-[11px] text-muted">
                          Parts: {order.parts.map((part) => `${part.itemCode} × ${qty(part.quantity)}`).join(", ")}
                        </div>
                      )}
                      {(order.failureCode || order.causeCode) && (
                        <div className="mt-0.5 text-[11px] text-muted">
                          {order.failureCode ?? "—"} / {order.causeCode ?? "—"}
                          {order.rcaText ? ` · ${order.rcaText}` : ""}
                        </div>
                      )}
                      {order.assignedTo && <div className="mt-0.5 text-[11px] text-muted">Assigned to {order.assignedTo}</div>}
                    </Td>
                    <Td>
                      <Badge tone={statusTone(order.status)}>{humanize(order.status)}</Badge>
                      {order.scheduledDate && <div className="mt-1 text-[11px] text-muted">Due {dateOnly(order.scheduledDate)}</div>}
                    </Td>
                    <Td className="whitespace-nowrap text-xs">
                      <div className="font-semibold text-ink">{money(order.totalCost)}</div>
                      <div className="mt-0.5 text-[11px] text-muted">
                        Parts {money(order.partsCost)} · Lab {money(order.labourCost)}
                      </div>
                    </Td>
                    <Td>
                      <div className="flex flex-wrap items-center gap-1.5">
                        {canManage && order.status === "open" && (
                          <Button size="sm" disabled={busy} onClick={() => void startWorkOrder(order)}>
                            {busy ? "Working…" : "Start"}
                          </Button>
                        )}
                        {canManage && (order.status === "open" || order.status === "in_progress") && (
                          <>
                            <Button size="sm" variant="secondary" disabled={busy} onClick={() => setPartOrder(order)}>
                              Issue part
                            </Button>
                            <Button size="sm" variant="secondary" disabled={busy} onClick={() => setCompleteOrder(order)}>
                              Complete
                            </Button>
                          </>
                        )}
                        {canManage && order.status === "completed" && (
                          <Button size="sm" variant="secondary" disabled={busy} onClick={() => void closeWorkOrder(order)}>
                            {busy ? "Working…" : "Close"}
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

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Preventive schedules</h2>
            <p className="mt-0.5 text-xs text-muted">Due schedules generate preventive work orders when run, advancing the next due date automatically</p>
          </div>
          <Badge>{scheduleList.length} schedule{scheduleList.length === 1 ? "" : "s"}</Badge>
        </div>
        {schedules.isLoading && <LoadingText />}
        {schedules.isError && <ErrorText message={errorMessage(schedules.error)} />}
        {schedules.data && (
          <Table>
            <THead>
              <Th>Asset</Th>
              <Th>Schedule</Th>
              <Th>Task</Th>
              <Th className="text-right">Frequency</Th>
              <Th>Priority</Th>
              <Th>Next due</Th>
              <Th>Last generated</Th>
              <Th>Status</Th>
            </THead>
            <TBody>
              {scheduleList.length === 0 && <EmptyRow colSpan={8} message="No preventive schedules defined." />}
              {scheduleList.map((schedule) => {
                const due = schedule.isActive && dateOnly(schedule.nextDueAt) <= today;
                return (
                  <Tr key={schedule.id}>
                    <Td>
                      <div className="text-xs font-medium text-ink">{schedule.assetName}</div>
                      <div className="mt-0.5 font-mono text-[11px] text-muted">{schedule.assetCode}</div>
                    </Td>
                    <Td className="text-xs">{schedule.name}</Td>
                    <Td className="max-w-[220px] truncate text-xs text-muted">{schedule.taskDescription ?? "—"}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">every {schedule.frequencyDays}d</Td>
                    <Td className="text-xs">{humanize(schedule.priority)}</Td>
                    <Td className="whitespace-nowrap text-xs">
                      <span className={due ? "font-semibold text-warn" : ""}>{dateOnly(schedule.nextDueAt)}</span>
                      {due && (
                        <span className="ml-1.5">
                          <Badge tone="warn">Due</Badge>
                        </span>
                      )}
                    </Td>
                    <Td className="whitespace-nowrap text-[11px] text-muted">
                      {schedule.lastGeneratedAt ? formatDateTime(schedule.lastGeneratedAt) : "Never"}
                    </Td>
                    <Td>
                      <Badge tone={schedule.isActive ? "good" : "neutral"}>{schedule.isActive ? "Active" : "Paused"}</Badge>
                    </Td>
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
      </Card>

      {newOrderOpen && (
        <NewWorkOrderModal
          assets={assets.data ?? []}
          onClose={() => setNewOrderOpen(false)}
          onDone={(message) => {
            setNewOrderOpen(false);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
      {newScheduleOpen && (
        <NewScheduleModal
          assets={assets.data ?? []}
          onClose={() => setNewScheduleOpen(false)}
          onDone={(message) => {
            setNewScheduleOpen(false);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
      {partOrder && (
        <IssuePartModal
          order={partOrder}
          items={items.data ?? []}
          stores={stores}
          bins={bins}
          onClose={() => setPartOrder(null)}
          onDone={(message) => {
            setPartOrder(null);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
      {completeOrder && (
        <CompleteWorkOrderModal
          order={completeOrder}
          onClose={() => setCompleteOrder(null)}
          onDone={(message) => {
            setCompleteOrder(null);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function NewWorkOrderModal({
  assets,
  onClose,
  onDone,
}: {
  assets: AssetResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [assetId, setAssetId] = useState("");
  const [type, setType] = useState("breakdown");
  const [priority, setPriority] = useState("high");
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [scheduledDate, setScheduledDate] = useState(todayIso());
  const [assignedTo, setAssignedTo] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!assetId || !title.trim()) {
      setError("Asset and title are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<MaintenanceWorkOrderResponse>(
        api.POST("/api/v1/maintenance/work-orders", {
          body: {
            assetId,
            type,
            title: title.trim(),
            description: description.trim() || null,
            priority,
            scheduledDate: scheduledDate || null,
            assignedTo: assignedTo.trim() || null,
          },
        }),
      );
      onDone(`Work order ${created.workOrderNo} created (${humanize(created.type)} · ${humanize(created.priority)}).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New work order"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Create work order"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Asset</span>
          <Select value={assetId} onChange={(event) => setAssetId(event.target.value)}>
            <option value="">Select asset…</option>
            {assets.map((asset) => (
              <option key={asset.id} value={asset.id}>
                {asset.code} · {asset.name} ({humanize(asset.type)})
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Type</span>
          <Select value={type} onChange={(event) => setType(event.target.value)}>
            <option value="breakdown">Breakdown</option>
            <option value="corrective">Corrective</option>
            <option value="preventive">Preventive</option>
            <option value="calibration">Calibration</option>
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Priority</span>
          <Select value={priority} onChange={(event) => setPriority(event.target.value)}>
            <option value="low">Low</option>
            <option value="medium">Medium</option>
            <option value="high">High</option>
            <option value="critical">Critical</option>
          </Select>
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Title</span>
          <TextInput value={title} onChange={(event) => setTitle(event.target.value)} placeholder="e.g. Radio unit overheating alarm" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Description</span>
          <TextInput value={description} onChange={(event) => setDescription(event.target.value)} placeholder="Observed symptoms and context" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Scheduled date</span>
          <TextInput type="date" value={scheduledDate} onChange={(event) => setScheduledDate(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Assigned to</span>
          <TextInput value={assignedTo} onChange={(event) => setAssignedTo(event.target.value)} placeholder="Technician or crew" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}

function NewScheduleModal({
  assets,
  onClose,
  onDone,
}: {
  assets: AssetResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [assetId, setAssetId] = useState("");
  const [name, setName] = useState("");
  const [taskDescription, setTaskDescription] = useState("");
  const [frequencyDays, setFrequencyDays] = useState("30");
  const [priority, setPriority] = useState("medium");
  const [nextDueAt, setNextDueAt] = useState(todayIso());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!assetId || !name.trim()) {
      setError("Asset and schedule name are required.");
      return;
    }
    if (!(Number(frequencyDays) >= 1)) {
      setError("Frequency days must be at least 1.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<PreventiveScheduleResponse>(
        api.POST("/api/v1/maintenance/preventive-schedules", {
          body: {
            assetId,
            name: name.trim(),
            taskDescription: taskDescription.trim() || null,
            frequencyDays: Number(frequencyDays),
            priority,
            nextDueAt: nextDueAt || null,
          },
        }),
      );
      onDone(`Preventive schedule "${created.name}" created for ${created.assetCode}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New preventive schedule"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Create schedule"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Asset</span>
          <Select value={assetId} onChange={(event) => setAssetId(event.target.value)}>
            <option value="">Select asset…</option>
            {assets.map((asset) => (
              <option key={asset.id} value={asset.id}>
                {asset.code} · {asset.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Schedule name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. Monthly generator inspection" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Task description</span>
          <TextInput value={taskDescription} onChange={(event) => setTaskDescription(event.target.value)} placeholder="Checklist for the technician" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Frequency days</span>
          <TextInput type="number" min="1" step="1" value={frequencyDays} onChange={(event) => setFrequencyDays(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Priority</span>
          <Select value={priority} onChange={(event) => setPriority(event.target.value)}>
            <option value="low">Low</option>
            <option value="medium">Medium</option>
            <option value="high">High</option>
            <option value="critical">Critical</option>
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Next due date</span>
          <TextInput type="date" value={nextDueAt} onChange={(event) => setNextDueAt(event.target.value)} />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}

function IssuePartModal({
  order,
  items,
  stores,
  bins,
  onClose,
  onDone,
}: {
  order: MaintenanceWorkOrderResponse;
  items: ItemResponse[];
  stores: StoreOption[];
  bins: BinOption[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const activeItems = items.filter((item) => item.isActive);
  const [itemId, setItemId] = useState("");
  const [storeId, setStoreId] = useState(stores[0]?.id ?? "");
  const [binId, setBinId] = useState(() => bins.find((bin) => bin.storeId === (stores[0]?.id ?? ""))?.id ?? "");
  const [quantity, setQuantity] = useState("1");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const storeBins = bins.filter((bin) => bin.storeId === storeId);

  async function submit() {
    if (!itemId || !storeId || !binId) {
      setError("Spare item, store and bin are required.");
      return;
    }
    if (!(Number(quantity) > 0)) {
      setError("Quantity must be greater than zero.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const updated = await unwrap<MaintenanceWorkOrderResponse>(
        api.POST("/api/v1/maintenance/work-orders/{id}/parts", {
          params: { path: { id: order.id } },
          body: {
            itemId,
            storeId,
            binId,
            quantity: Number(quantity),
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(`Part issued to ${updated.workOrderNo} — parts cost ${money(updated.partsCost)}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Issue part — ${order.workOrderNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Issuing…" : "Issue part"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        Spare parts are issued FIFO from the selected bin to {order.assetCode} and charged to maintenance (Dr 5100 / Cr 1300).
      </p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Spare item</span>
          <Select value={itemId} onChange={(event) => setItemId(event.target.value)}>
            <option value="">Select spare item…</option>
            {activeItems.map((item) => (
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
              const nextBin = bins.find((bin) => bin.storeId === event.target.value);
              setBinId(nextBin?.id ?? "");
            }}
          >
            {stores.length === 0 && <option value="">No stores</option>}
            {stores.map((store) => (
              <option key={store.id} value={store.id}>
                {store.code} · {store.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Bin</span>
          <Select value={binId} onChange={(event) => setBinId(event.target.value)}>
            {storeBins.length === 0 && <option value="">No bins</option>}
            {storeBins.map((bin) => (
              <option key={bin.id} value={bin.id}>
                {bin.code} · {bin.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Quantity</span>
          <TextInput type="number" min="0" step="0.01" value={quantity} onChange={(event) => setQuantity(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional issue remarks" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}

function CompleteWorkOrderModal({
  order,
  onClose,
  onDone,
}: {
  order: MaintenanceWorkOrderResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [failureCode, setFailureCode] = useState(order.failureCode ?? "");
  const [causeCode, setCauseCode] = useState(order.causeCode ?? "");
  const [rcaText, setRcaText] = useState(order.rcaText ?? "");
  const [actualHours, setActualHours] = useState("1");
  const [downtimeMinutes, setDowntimeMinutes] = useState("60");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const updated = await unwrap<MaintenanceWorkOrderResponse>(
        api.POST("/api/v1/maintenance/work-orders/{id}/complete", {
          params: { path: { id: order.id } },
          body: {
            actualHours: actualHours.trim() === "" ? null : Number(actualHours),
            downtimeMinutes: downtimeMinutes.trim() === "" ? null : Number(downtimeMinutes),
            failureCode: failureCode.trim() || null,
            causeCode: causeCode.trim() || null,
            rcaText: rcaText.trim() || null,
            notes: notes.trim() || null,
          },
        }),
      );
      onDone(
        `Work order ${updated.workOrderNo} completed — labour ${money(updated.labourCost)}, downtime ${qty(updated.downtimeMinutes ?? 0)} min.`,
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
      title={`Complete work order — ${order.workOrderNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Completing…" : "Complete work order"}
          </Button>
        </>
      }
    >
      {order.type === "breakdown" && (
        <p className="rounded-md border border-warn/30 bg-warn-soft px-3 py-2 text-xs text-warn">
          Breakdown work orders require a failure code, cause code and root-cause analysis text before completion.
        </p>
      )}
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Failure code</span>
          <TextInput value={failureCode} onChange={(event) => setFailureCode(event.target.value)} placeholder="e.g. PWR-FAIL" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Cause code</span>
          <TextInput value={causeCode} onChange={(event) => setCauseCode(event.target.value)} placeholder="e.g. OVERHEAT" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">RCA text</span>
          <TextInput value={rcaText} onChange={(event) => setRcaText(event.target.value)} placeholder="Root cause analysis summary" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Actual hours</span>
          <TextInput type="number" min="0" step="0.25" value={actualHours} onChange={(event) => setActualHours(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Downtime minutes</span>
          <TextInput type="number" min="0" step="1" value={downtimeMinutes} onChange={(event) => setDowntimeMinutes(event.target.value)} />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional closure remarks" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}
