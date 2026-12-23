import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, StatCard, SuccessText, TextArea } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type ControlTowerResponse,
  type HoldResponse,
  type TraceExceptionResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, num, statusTone } from "../lib/ops";

export function TraceControlTowerPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("trace.tower.read") || hasPermission("trace.master.manage") || hasPermission("trace.unit.read");
  if (!allowed) {
    return <NoAccess permission="trace.tower.read" />;
  }
  return <TowerContent />;
}

function TowerContent() {
  const { hasPermission } = useAuth();
  const queryClient = useQueryClient();
  const canTower = hasPermission("trace.tower.read") || hasPermission("trace.master.manage");
  const canResolve = hasPermission("trace.master.manage") || hasPermission("trace.override.request");
  const canRelease = hasPermission("trace.hold.release");
  const [resolving, setResolving] = useState<TraceExceptionResponse | null>(null);
  const [releasing, setReleasing] = useState<HoldResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const tower = useQuery({
    queryKey: ["trace", "tower"],
    queryFn: () => unwrap<ControlTowerResponse>(api.GET("/api/v1/trace/control-tower")),
    enabled: canTower,
    refetchInterval: 15_000,
  });
  const holds = useQuery({
    queryKey: ["trace", "holds", "active"],
    queryFn: () => unwrap<HoldResponse[]>(api.GET("/api/v1/trace/holds", { params: { query: { status: "active" } } })),
    refetchInterval: 15_000,
  });
  const exceptions = useQuery({
    queryKey: ["trace", "exceptions", "open"],
    queryFn: () => unwrap<TraceExceptionResponse[]>(api.GET("/api/v1/trace/exceptions", { params: { query: { status: "open" } } })),
    refetchInterval: 15_000,
  });

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["trace"] });
  }

  const data = tower.data;
  const holdList = holds.data ?? [];
  const exceptionList = exceptions.data ?? [];
  const maxStageVolume = data ? Math.max(1, ...data.stages.map((stage) => Math.max(num(stage.inCount), num(stage.outCount), num(stage.wip)))) : 1;
  const balanced = data ? data.reconciliation.every((row) => num(row.variance) === 0) : false;

  return (
    <div className="space-y-5">
      <PageHeader
        title="Trace Control Tower"
        subtitle="Live stage funnel, reconciliation (in − out − WIP = 0), holds, open exceptions and the scan event feed"
        actions={
          <Button variant="secondary" onClick={() => invalidate()} disabled={tower.isFetching}>
            {tower.isFetching ? "Refreshing…" : "Refresh"}
          </Button>
        }
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      {!canTower && (
        <Card>
          <p className="text-sm text-ink-2">Your role can view trace units but not the control tower or reconciliation.</p>
        </Card>
      )}

      {data && (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-6">
          <StatCard label="Total units" value={String(data.kpis.totalUnits)} hint={`Route ${data.routeCode}`} />
          <StatCard label="WIP units" value={String(data.kpis.wipUnits)} hint="Active or packed" />
          <StatCard
            label="Open exceptions"
            value={String(data.kpis.openExceptions)}
            hint="Never silently dropped"
            hintTone={num(data.kpis.openExceptions) > 0 ? "warn" : "good"}
          />
          <StatCard
            label="Active holds"
            value={String(data.kpis.activeHolds)}
            hint="Unit and stage holds"
            hintTone={num(data.kpis.activeHolds) > 0 ? "bad" : "good"}
          />
          <StatCard label="Scans today" value={String(data.kpis.scansToday)} hint="All scan events since 00:00 UTC" />
          <StatCard
            label="Duplicate rejections"
            value={String(data.kpis.duplicateRejections)}
            hint="409 TRACE_DUPLICATE_SCAN today"
            hintTone={num(data.kpis.duplicateRejections) > 0 ? "warn" : "good"}
          />
        </div>
      )}

      {tower.isLoading && <LoadingText />}
      {tower.isError && <ErrorText message={errorMessage(tower.error)} />}

      {data && (
        <>
          <div className="grid gap-5 xl:grid-cols-2">
            <Card>
              <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                <div>
                  <h2 className="text-[15px] font-semibold text-ink">Stage funnel</h2>
                  <p className="mt-0.5 text-xs text-muted">{data.routeName} · unit flow by stage with inspection gates</p>
                </div>
                <Badge>{data.stages.length} stages</Badge>
              </div>
              <Table>
                <THead>
                  <Th>Stage</Th>
                  <Th>Gate</Th>
                  <Th className="text-right">In</Th>
                  <Th className="text-right">Out</Th>
                  <Th className="text-right">WIP</Th>
                  <Th className="text-right">Holds</Th>
                  <Th className="min-w-[120px]">Flow</Th>
                </THead>
                <TBody>
                  {data.stages.map((stage) => (
                    <Tr key={stage.stageCode}>
                      <Td>
                        <div className="text-xs font-semibold text-ink">{humanize(stage.stageCode)}</div>
                        <div className="mt-0.5 text-[11px] text-muted">{stage.stageName}</div>
                      </Td>
                      <Td>{stage.requiresInspection ? <Badge tone="warn">QC gate</Badge> : <span className="text-xs text-muted">—</span>}</Td>
                      <Td className="text-right text-xs">{stage.inCount}</Td>
                      <Td className="text-right text-xs">{stage.outCount}</Td>
                      <Td className="text-right text-xs font-semibold text-ink">{stage.wip}</Td>
                      <Td className={`text-right text-xs ${num(stage.holdCount) > 0 ? "font-semibold text-danger" : ""}`}>{stage.holdCount}</Td>
                      <Td>
                        <div className="space-y-1">
                          <div className="h-1.5 overflow-hidden rounded-full bg-paper">
                            <div className="h-full rounded-full bg-teal" style={{ width: `${(num(stage.wip) / maxStageVolume) * 100}%` }} />
                          </div>
                          <div className="text-[10px] text-muted">{stage.wip} in stage</div>
                        </div>
                      </Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
            </Card>

            <Card>
              <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                <div>
                  <h2 className="text-[15px] font-semibold text-ink">Stage reconciliation</h2>
                  <p className="mt-0.5 text-xs text-muted">Variance = in − out − live WIP; zero means every movement is accounted for</p>
                </div>
                <Badge tone={balanced ? "good" : "bad"}>
                  {balanced ? "Balanced" : "Variance detected"}
                </Badge>
              </div>
              <Table>
                <THead>
                  <Th>Stage</Th>
                  <Th className="text-right">In</Th>
                  <Th className="text-right">Out</Th>
                  <Th className="text-right">WIP</Th>
                  <Th className="text-right">Variance</Th>
                </THead>
                <TBody>
                  {data.reconciliation.map((row) => (
                    <Tr key={row.stageCode}>
                      <Td className="text-xs font-medium text-ink">{humanize(row.stageCode)}</Td>
                      <Td className="text-right text-xs">{row.inCount}</Td>
                      <Td className="text-right text-xs">{row.outCount}</Td>
                      <Td className="text-right text-xs">{row.wip}</Td>
                      <Td className="text-right">
                        <Badge tone={num(row.variance) === 0 ? "good" : "bad"}>{row.variance}</Badge>
                      </Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
            </Card>
          </div>

          <div className="grid gap-5 xl:grid-cols-2">
            <Card>
              <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                <div>
                  <h2 className="text-[15px] font-semibold text-ink">Open exceptions</h2>
                  <p className="mt-0.5 text-xs text-muted">Duplicates, out-of-sequence, QC gate and hold blocks captured for resolution</p>
                </div>
                <Badge tone={exceptionList.length > 0 ? "warn" : "good"}>{exceptionList.length} open</Badge>
              </div>
              {exceptions.isLoading && <LoadingText />}
              {exceptions.isError && <ErrorText message={errorMessage(exceptions.error)} />}
              {exceptions.data && (
                <Table>
                  <THead>
                    <Th>Exception</Th>
                    <Th>Type</Th>
                    <Th>Unit / stage</Th>
                    <Th>Message</Th>
                    <Th>Raised</Th>
                    <Th>Actions</Th>
                  </THead>
                  <TBody>
                    {exceptionList.length === 0 && <EmptyRow colSpan={6} message="No open trace exceptions." />}
                    {exceptionList.map((item) => (
                      <Tr key={item.id}>
                        <Td className="font-mono text-[11px] font-semibold text-ink">{item.exceptionNo}</Td>
                        <Td>
                          <Badge tone={item.exceptionType === "duplicate_scan" ? "warn" : "bad"}>{humanize(item.exceptionType)}</Badge>
                        </Td>
                        <Td className="text-xs">
                          <div className="font-mono text-[11px] text-ink">{item.unitSerial ?? "—"}</div>
                          <div className="mt-0.5 text-[11px] text-muted">{item.stageCode ?? "—"}</div>
                        </Td>
                        <Td className="max-w-[240px] text-[11px] text-muted">{item.message}</Td>
                        <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(item.createdAt)}</Td>
                        <Td>
                          {canResolve ? (
                            <Button size="sm" variant="secondary" onClick={() => setResolving(item)}>
                              Resolve
                            </Button>
                          ) : (
                            <span className="text-[11px] text-muted">View only</span>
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
                  <h2 className="text-[15px] font-semibold text-ink">Active holds</h2>
                  <p className="mt-0.5 text-xs text-muted">Unit or stage holds block scans with HOLD_ACTIVE until released</p>
                </div>
                <Badge tone={holdList.length > 0 ? "bad" : "good"}>{holdList.length} active</Badge>
              </div>
              {holds.isLoading && <LoadingText />}
              {holds.isError && <ErrorText message={errorMessage(holds.error)} />}
              {holds.data && (
                <Table>
                  <THead>
                    <Th>Scope</Th>
                    <Th>Type</Th>
                    <Th>Reason</Th>
                    <Th>Created</Th>
                    <Th>Actions</Th>
                  </THead>
                  <TBody>
                    {holdList.length === 0 && <EmptyRow colSpan={5} message="No active holds." />}
                    {holdList.map((hold) => (
                      <Tr key={hold.id}>
                        <Td className="text-xs">
                          <div className="font-mono text-[11px] text-ink">{hold.unitSerial ?? "Stage-wide"}</div>
                          <div className="mt-0.5 text-[11px] text-muted">{hold.stageCode ? humanize(hold.stageCode) : "Any stage"}</div>
                        </Td>
                        <Td>
                          <Badge tone="bad">{humanize(hold.holdType)}</Badge>
                        </Td>
                        <Td className="max-w-[220px] text-[11px] text-muted">{hold.reason}</Td>
                        <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(hold.createdAt)}</Td>
                        <Td>
                          {canRelease ? (
                            <Button size="sm" variant="secondary" onClick={() => setReleasing(hold)}>
                              Release
                            </Button>
                          ) : (
                            <span className="text-[11px] text-muted">View only</span>
                          )}
                        </Td>
                      </Tr>
                    ))}
                  </TBody>
                </Table>
              )}
            </Card>
          </div>

          <Card>
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-[15px] font-semibold text-ink">Live scan feed</h2>
                <p className="mt-0.5 text-xs text-muted">Latest scan events across all devices and operators</p>
              </div>
              <Badge>{data.liveFeed.length} latest events</Badge>
            </div>
            <Table>
              <THead>
                <Th>Time</Th>
                <Th>Unit</Th>
                <Th>Type</Th>
                <Th>Stage</Th>
                <Th>Scan</Th>
                <Th>Status</Th>
                <Th>Device</Th>
              </THead>
              <TBody>
                {data.liveFeed.length === 0 && <EmptyRow colSpan={7} message="No scan events recorded yet." />}
                {data.liveFeed.map((event) => (
                  <Tr key={event.eventId}>
                    <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(event.occurredAt)}</Td>
                    <Td className="font-mono text-[11px] font-semibold text-ink">{event.unitSerial}</Td>
                    <Td className="text-xs">{humanize(event.unitType)}</Td>
                    <Td className="text-xs">{humanize(event.stageCode)}</Td>
                    <Td>
                      <Badge tone={event.scanType === "out" ? "warn" : "neutral"}>{humanize(event.scanType)}</Badge>
                    </Td>
                    <Td>
                      <Badge tone={statusTone(event.status)}>{humanize(event.status)}</Badge>
                    </Td>
                    <Td className="font-mono text-[11px] text-muted">{event.deviceId ?? "—"}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          </Card>
        </>
      )}

      {resolving && (
        <ResolveExceptionModal
          exception={resolving}
          onClose={() => setResolving(null)}
          onDone={(message) => {
            setResolving(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {releasing && (
        <ReleaseHoldModal
          hold={releasing}
          onClose={() => setReleasing(null)}
          onDone={(message) => {
            setReleasing(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function ResolveExceptionModal({
  exception,
  onClose,
  onDone,
}: {
  exception: TraceExceptionResponse;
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
      const updated = await unwrap<TraceExceptionResponse>(
        api.POST("/api/v1/trace/exceptions/{id}/resolve", {
          params: { path: { id: exception.id } },
          body: { resolutionNotes: notes.trim() },
        }),
      );
      onDone(`Exception ${updated.exceptionNo} resolved.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Resolve ${exception.exceptionNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Resolve exception"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">{exception.message}</p>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Resolution notes</span>
        <TextArea rows={3} value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="How was the exception dispositioned?" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}

function ReleaseHoldModal({
  hold,
  onClose,
  onDone,
}: {
  hold: HoldResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!reason.trim()) {
      setError("Release reason is required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await unwrap<HoldResponse>(
        api.POST("/api/v1/trace/holds/{id}/release", {
          params: { path: { id: hold.id } },
          body: { releaseReason: reason.trim() },
        }),
      );
      onDone(`Hold released for ${hold.unitSerial ?? hold.stageCode ?? "stage"}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Release ${hold.holdType} hold`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Releasing…" : "Release hold"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {hold.unitSerial ? `Unit ${hold.unitSerial}` : "Stage"} · {hold.stageCode ? humanize(hold.stageCode) : "any stage"} — {hold.reason}
      </p>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Release reason</span>
        <TextArea rows={3} value={reason} onChange={(event) => setReason(event.target.value)} placeholder="Evidence or approval that clears the hold" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}
