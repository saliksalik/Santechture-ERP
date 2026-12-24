import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { MfaDialog } from "../components/MfaDialog";
import { NoAccess } from "../components/PermissionGate";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  ApiError,
  api,
  errorMessage,
  unwrap,
  type OverrideResponse,
  type ScanResponse,
  type TraceExceptionResponse,
  type TraceRouteResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { useStepUp } from "../lib/auth/stepUp";
import { formatDateTime } from "../lib/format";
import { humanize, statusTone } from "../lib/ops";

function newKey(prefix: string) {
  const random = typeof crypto !== "undefined" && "randomUUID" in crypto ? crypto.randomUUID() : `${Date.now()}-${Math.random().toString(16).slice(2)}`;
  return `${prefix}-${random}`;
}

export function TraceScanConsolePage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("trace.scan.write") ||
    hasPermission("trace.unit.read") ||
    hasPermission("trace.tower.read") ||
    hasPermission("trace.master.manage");
  if (!allowed) {
    return <NoAccess permission="trace.scan.write" />;
  }
  return <ScanConsoleContent />;
}

function ScanConsoleContent() {
  const { hasPermission } = useAuth();
  const canScan = hasPermission("trace.scan.write");
  const canOverride = hasPermission("trace.override.request");
  const queryClient = useQueryClient();
  const stepUp = useStepUp();

  const [serial, setSerial] = useState("");
  const [stageCode, setStageCode] = useState("");
  const [scanType, setScanType] = useState("out");
  const [deviceId, setDeviceId] = useState("scan-console");
  const [location, setLocation] = useState("");
  const [childSerials, setChildSerials] = useState("");
  const [idempotencyKey, setIdempotencyKey] = useState(() => newKey("ui-scan"));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [problem, setProblem] = useState<{ code: string; status: number; message: string; details: Record<string, unknown> } | null>(null);
  const [result, setResult] = useState<ScanResponse | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const [overrideSerial, setOverrideSerial] = useState("");
  const [overrideStage, setOverrideStage] = useState("TESTING");
  const [overrideScanType, setOverrideScanType] = useState("out");
  const [overrideReason, setOverrideReason] = useState("");
  const [overrideApprover, setOverrideApprover] = useState("");
  const [overrideBusy, setOverrideBusy] = useState(false);
  const [overrideError, setOverrideError] = useState<string | null>(null);
  const [overrideSuccess, setOverrideSuccess] = useState<string | null>(null);
  const [approveId, setApproveId] = useState("");
  const [approveBusy, setApproveBusy] = useState(false);
  const [approveError, setApproveError] = useState<string | null>(null);
  const [approveSuccess, setApproveSuccess] = useState<string | null>(null);

  const routes = useQuery({
    queryKey: ["trace", "routes"],
    queryFn: () => unwrap<TraceRouteResponse[]>(api.GET("/api/v1/trace/routes")),
  });
  const exceptions = useQuery({
    queryKey: ["trace", "exceptions", "open"],
    queryFn: () => unwrap<TraceExceptionResponse[]>(api.GET("/api/v1/trace/exceptions", { params: { query: { status: "open" } } })),
    refetchInterval: 15_000,
  });

  const stages = routes.data?.[0]?.stages ?? [];

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["trace"] });
  }

  async function submitScan(event: FormEvent) {
    event.preventDefault();
    if (!serial.trim()) {
      setError("Serial is required.");
      return;
    }
    setBusy(true);
    setError(null);
    setProblem(null);
    setResult(null);
    setSuccess(null);
    try {
      const response = await unwrap<ScanResponse>(
        api.POST("/api/v1/trace/scans", {
          headers: { "Idempotency-Key": idempotencyKey.trim() },
          body: {
            serial: serial.trim().toUpperCase(),
            stageCode: stageCode || null,
            scanType,
            year: null,
            deviceId: deviceId.trim() || null,
            location: location.trim() || null,
            childSerials:
              scanType === "pack"
                ? childSerials
                    .split(",")
                    .map((item) => item.trim().toUpperCase())
                    .filter((item) => item.length > 0)
                : null,
          },
        }),
      );
      setResult(response);
      setSuccess(
        `${response.unitSerial} ${humanize(response.scanType)} @ ${humanize(response.stageCode)} accepted${response.nextStageCode ? ` - next stage ${humanize(response.nextStageCode)}` : ""}.`,
      );
      setIdempotencyKey(newKey("ui-scan"));
      invalidate();
    } catch (caught) {
      if (caught instanceof ApiError) {
        setProblem({ code: caught.code, status: caught.status, message: caught.message, details: caught.details as Record<string, unknown> });
      }
      setError(errorMessage(caught));
      setIdempotencyKey(newKey("ui-scan"));
      invalidate();
    } finally {
      setBusy(false);
    }
  }

  async function submitOverride(event: FormEvent) {
    event.preventDefault();
    if (!overrideSerial.trim() || !overrideReason.trim() || !overrideApprover.trim()) {
      setOverrideError("Serial, reason and second approver email are required.");
      return;
    }
    setOverrideBusy(true);
    setOverrideError(null);
    setOverrideSuccess(null);
    try {
      const response = await stepUp.run(() =>
        unwrap<OverrideResponse>(
          api.POST("/api/v1/trace/overrides", {
            body: {
              unitSerial: overrideSerial.trim().toUpperCase(),
              year: null,
              stageCode: overrideStage || null,
              scanType: overrideScanType,
              reason: overrideReason.trim(),
              secondApproverEmail: overrideApprover.trim(),
            },
          }),
        ),
      );
      setOverrideSuccess(
        `Override request ${response.outcome.toUpperCase()} for ${response.unitSerial} at ${humanize(response.stageCode)} - request ID ${response.id}. Awaiting approval by ${response.secondApproverEmail}.`,
      );
      setOverrideReason("");
      invalidate();
    } catch (caught) {
      setOverrideError(errorMessage(caught));
    } finally {
      setOverrideBusy(false);
    }
  }

  async function submitApprove(event: FormEvent) {
    event.preventDefault();
    if (!approveId.trim()) {
      setApproveError("Override request ID is required.");
      return;
    }
    setApproveBusy(true);
    setApproveError(null);
    setApproveSuccess(null);
    try {
      const response = await unwrap<OverrideResponse>(
        api.POST("/api/v1/trace/overrides/{id}/approve", { params: { path: { id: approveId.trim() } } }),
      );
      setApproveSuccess(
        `Override ${response.id} ${response.outcome.toUpperCase()} recorded for ${response.unitSerial} at ${humanize(response.stageCode)} (approved by ${response.secondApproverEmail}).`,
      );
      setApproveId("");
      invalidate();
    } catch (caught) {
      setApproveError(errorMessage(caught));
    } finally {
      setApproveBusy(false);
    }
  }

  const openExceptions = exceptions.data ?? [];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Scan Console"
        subtitle="Send scan events with an idempotency key as an authenticated operator (trace.scan.write); duplicates return 409 with the original event"
      />

      <div className="grid gap-5 xl:grid-cols-[1.2fr_1fr]">
        <Card title="Post a scan event">
          {!canScan && (
            <p className="mb-3 rounded-md border border-warn/30 bg-warn-soft px-3 py-2 text-xs text-warn">
              Your role can view the console but needs trace.scan.write to post scans.
            </p>
          )}
          <form className="grid gap-3 sm:grid-cols-2" onSubmit={submitScan}>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Unit serial</span>
              <TextInput value={serial} onChange={(event) => setSerial(event.target.value)} placeholder="e.g. DV-2026-000001" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Scan type</span>
              <Select aria-label="Scan type" value={scanType} onChange={(event) => setScanType(event.target.value)}>
                <option value="out">Out - leave current stage / advance</option>
                <option value="in">In - arrival acknowledgement / advance</option>
                <option value="qc">QC scan</option>
                <option value="pack">Pack - consume child serials</option>
                <option value="unpack">Unpack - release children</option>
                <option value="consume">Consume</option>
                <option value="decommission">Decommission scan</option>
              </Select>
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Stage</span>
              <Select aria-label="Stage" value={stageCode} onChange={(event) => setStageCode(event.target.value)}>
                <option value="">Current / target stage…</option>
                {stages.map((stage) => (
                  <option key={stage.code} value={stage.code}>
                    {stage.name} ({stage.code})
                  </option>
                ))}
              </Select>
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Device id</span>
              <TextInput value={deviceId} onChange={(event) => setDeviceId(event.target.value)} placeholder="Scan station id" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Location (optional)</span>
              <TextInput value={location} onChange={(event) => setLocation(event.target.value)} placeholder="Station / cell" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Idempotency key</span>
              <div className="flex gap-2">
                <TextInput value={idempotencyKey} onChange={(event) => setIdempotencyKey(event.target.value)} />
                <Button variant="secondary" onClick={() => setIdempotencyKey(newKey("ui-scan"))}>
                  New
                </Button>
              </div>
            </label>
            {scanType === "pack" && (
              <label className="block text-sm sm:col-span-2">
                <span className="mb-1 block text-ink-2">Child serials (comma separated)</span>
                <TextInput value={childSerials} onChange={(event) => setChildSerials(event.target.value)} placeholder="DV-2026-000001, DV-2026-000002" />
              </label>
            )}
            <div className="sm:col-span-2">
              <Button type="submit" disabled={busy || !canScan}>
                {busy ? "Sending…" : "Send scan"}
              </Button>
            </div>
          </form>

          <div className="mt-4 space-y-3">
            <ErrorText message={error} />
            <SuccessText message={success} />
            {problem && (
              <div className="rounded-md border border-danger/25 bg-danger/5 p-3 text-xs text-ink-2">
                <div className="flex flex-wrap items-center gap-2">
                  <Badge tone="bad">HTTP {problem.status}</Badge>
                  <span className="font-mono text-[11px] font-semibold text-danger">{problem.code}</span>
                </div>
                <p className="mt-1.5 text-ink">{problem.message}</p>
                {typeof problem.details.originalEventId !== "undefined" && (
                  <p className="mt-1.5 font-mono text-[11px] text-muted">
                    Original event #{String(problem.details.originalEventId)} at {String(problem.details.originalOccurredAt)} · stage {String(problem.details.stageCode)} · status{" "}
                    {String(problem.details.originalStatus)}
                  </p>
                )}
                {typeof problem.details.exceptionNo !== "undefined" && (
                  <p className="mt-1 font-mono text-[11px] text-muted">Exception {String(problem.details.exceptionNo)} recorded as open.</p>
                )}
              </div>
            )}
            {result && (
              <div className="rounded-md border border-success/25 bg-success-soft p-3 text-xs text-ink-2">
                <div className="flex flex-wrap items-center gap-2">
                  <Badge tone={statusTone(result.eventStatus)}>{humanize(result.eventStatus)}</Badge>
                  <span className="font-mono text-[11px] font-semibold text-ink">Event #{result.eventId}</span>
                  <span className="text-[11px] text-muted">{formatDateTime(result.occurredAt)}</span>
                </div>
                <div className="mt-1.5 grid gap-1 sm:grid-cols-2">
                  <div>
                    Unit: <span className="font-mono text-ink">{result.unitSerial}</span> ({humanize(result.unitType)})
                  </div>
                  <div>
                    Unit status: <span className="text-ink">{humanize(result.unitStatus)}</span>
                  </div>
                  <div>
                    Scan: <span className="text-ink">{humanize(result.scanType)}</span> @ {humanize(result.stageCode)}
                  </div>
                  <div>
                    Next stage: <span className="text-ink">{result.nextStageCode ? humanize(result.nextStageCode) : "-"}</span>
                  </div>
                  <div>
                    Affected units: <span className="text-ink">{result.affectedUnits}</span>
                  </div>
                  <div>
                    Asset tag: <span className="font-mono text-ink">{result.assetTag ?? "-"}</span>
                  </div>
                </div>
                {result.message && <p className="mt-1.5 text-muted">{result.message}</p>}
              </div>
            )}
          </div>
        </Card>

        <div className="space-y-5">
          <Card>
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-[15px] font-semibold text-ink">Device API contract</h2>
                <p className="mt-0.5 text-xs text-muted">Machine scans use the device key and scope trace.scan.write</p>
              </div>
              <Badge>POST /api/v1/trace/scans</Badge>
            </div>
            <div className="space-y-1.5 rounded-md border border-line bg-paper/60 p-3 font-mono text-[11px] leading-relaxed text-ink-2">
              <div>
                <span className="font-semibold text-teal">POST</span> /api/v1/trace/scans
              </div>
              <div>X-Api-Key: &lt;device key with scope trace.scan.write&gt;</div>
              <div>Idempotency-Key: &lt;unique per scan&gt;</div>
              <div className="text-muted">{`{ "serial": "DV-2026-000001", "stageCode": "RECEIVING", "scanType": "out" }`}</div>
            </div>
            <ul className="mt-3 space-y-1.5 text-xs text-muted">
              <li>Duplicate scans return 409 TRACE_DUPLICATE_SCAN with originalEventId, originalOccurredAt and an open exception.</li>
              <li>QC gate blocks return 422 QC_GATE_BLOCKED until an accepted inspection exists for the stage.</li>
              <li>Active holds block with 422 HOLD_ACTIVE; unknown units and stages return 422.</li>
            </ul>
          </Card>

          {canOverride && (
            <Card title="Override / rescan (MFA step-up)">
              <p className="mb-3 text-xs text-muted">
                Request a QC gate or hold override with a reason, a fresh authenticator code and a nominated second approver. The nominated approver must approve the pending request before the override or rescan is recorded.
              </p>
              <form className="grid gap-3 sm:grid-cols-2" onSubmit={submitOverride}>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Unit serial</span>
                  <TextInput value={overrideSerial} onChange={(event) => setOverrideSerial(event.target.value)} placeholder="Blocked unit serial" />
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Stage</span>
                  <Select aria-label="Stage" value={overrideStage} onChange={(event) => setOverrideStage(event.target.value)}>
                    {stages.map((stage) => (
                      <option key={stage.code} value={stage.code}>
                        {stage.name} ({stage.code})
                      </option>
                    ))}
                  </Select>
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Scan type</span>
                  <Select aria-label="Scan type" value={overrideScanType} onChange={(event) => setOverrideScanType(event.target.value)}>
                    <option value="out">Out (advance stage)</option>
                    <option value="in">In (acknowledge)</option>
                  </Select>
                </label>
                <label className="block text-sm">
                  <span className="mb-1 block text-ink-2">Second approver email</span>
                  <TextInput value={overrideApprover} onChange={(event) => setOverrideApprover(event.target.value)} placeholder="approver@santechture.local" />
                </label>
                <label className="block text-sm sm:col-span-2">
                  <span className="mb-1 block text-ink-2">Reason</span>
                  <TextInput value={overrideReason} onChange={(event) => setOverrideReason(event.target.value)} placeholder="Why is the gate/hold bypass justified?" />
                </label>
                <div className="sm:col-span-2">
                  <Button type="submit" variant="secondary" disabled={overrideBusy}>
                    {overrideBusy ? "Recording…" : "Request override"}
                  </Button>
                </div>
              </form>
              <div className="mt-3 space-y-2">
                <ErrorText message={overrideError} />
                <SuccessText message={overrideSuccess} />
              </div>
            </Card>
          )}

          {canOverride && (
            <Card>
              <div className="mb-3">
                <h2 className="text-[15px] font-semibold text-ink">Approve pending override</h2>
                <p className="mt-0.5 text-xs text-muted">
                  Only the nominated second approver can approve; the override or rescan is recorded when approved.
                </p>
              </div>
              <form className="grid gap-3 sm:grid-cols-2" onSubmit={submitApprove}>
                <label className="block text-sm sm:col-span-2">
                  <span className="mb-1 block text-ink-2">Override request ID</span>
                  <TextInput value={approveId} onChange={(event) => setApproveId(event.target.value)} placeholder="Paste request ID from the requester" />
                </label>
                <div className="sm:col-span-2">
                  <Button type="submit" variant="secondary" disabled={approveBusy}>
                    {approveBusy ? "Approving…" : "Approve override"}
                  </Button>
                </div>
              </form>
              <div className="mt-3 space-y-2">
                <ErrorText message={approveError} />
                <SuccessText message={approveSuccess} />
              </div>
            </Card>
          )}
        </div>
      </div>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Recent open exceptions</h2>
            <p className="mt-0.5 text-xs text-muted">Every rejected or blocked scan leaves a traceable exception</p>
          </div>
          <Badge tone={openExceptions.length > 0 ? "warn" : "good"}>{openExceptions.length} open</Badge>
        </div>
        {exceptions.isLoading && <LoadingText />}
        {exceptions.data && (
          <div className="space-y-2">
            {openExceptions.length === 0 && <p className="text-xs text-muted">No open exceptions.</p>}
            {openExceptions.slice(0, 8).map((item) => (
              <div key={item.id} className="flex flex-wrap items-center gap-2 rounded-md border border-line bg-paper/50 px-3 py-2 text-xs">
                <span className="font-mono text-[11px] font-semibold text-ink">{item.exceptionNo}</span>
                <Badge tone={item.exceptionType === "duplicate_scan" ? "warn" : "bad"}>{humanize(item.exceptionType)}</Badge>
                <span className="font-mono text-[11px] text-ink-2">{item.unitSerial ?? "-"}</span>
                <span className="text-muted">{item.message}</span>
                <span className="ml-auto text-[11px] text-muted">{formatDateTime(item.createdAt)}</span>
              </div>
            ))}
          </div>
        )}
      </Card>

      <MfaDialog
        open={stepUp.dialog.open}
        title="Confirm override with authenticator"
        description="Step-up verification is required before an override is recorded."
        submitting={stepUp.dialog.submitting}
        error={stepUp.dialog.error}
        onSubmit={stepUp.dialog.submit}
        onCancel={stepUp.dialog.cancel}
      />
    </div>
  );
}
