import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type DecommissionRecordResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, statusTone } from "../lib/ops";

export function TraceDecommissionPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("trace.unit.read") ||
    hasPermission("trace.decommission.approve") ||
    hasPermission("trace.master.manage") ||
    hasPermission("trace.tower.read");
  if (!allowed) {
    return <NoAccess permission="trace.unit.read" />;
  }
  return <DecommissionContent />;
}

function DecommissionContent() {
  const { hasPermission } = useAuth();
  const canApprove = hasPermission("trace.decommission.approve");
  const queryClient = useQueryClient();

  const [unitSerial, setUnitSerial] = useState("");
  const [witnessName, setWitnessName] = useState("");
  const [approverEmail, setApproverEmail] = useState("");
  const [reason, setReason] = useState("");
  const [disposition, setDisposition] = useState("scrap");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [lastRecord, setLastRecord] = useState<DecommissionRecordResponse | null>(null);

  const records = useQuery({
    queryKey: ["trace", "decommission-records"],
    queryFn: () => unwrap<DecommissionRecordResponse[]>(api.GET("/api/v1/trace/decommission-records")),
    refetchInterval: 20_000,
  });

  const list = records.data ?? [];

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!unitSerial.trim() || !witnessName.trim() || !approverEmail.trim() || !reason.trim()) {
      setError("Serial, witness, approver email and reason are required.");
      return;
    }
    setBusy(true);
    setError(null);
    setSuccess(null);
    setLastRecord(null);
    try {
      const record = await unwrap<DecommissionRecordResponse>(
        api.POST("/api/v1/trace/decommission-records", {
          body: {
            unitSerial: unitSerial.trim().toUpperCase(),
            year: null,
            witnessName: witnessName.trim(),
            approverEmail: approverEmail.trim(),
            reason: reason.trim(),
            disposition,
            notes: notes.trim() || null,
          },
        }),
      );
      setLastRecord(record);
      setSuccess(
        `${record.unitSerial} decommissioned (${humanize(record.disposition)}) at ${humanize(record.finalStageCode)}${
          record.decommissionedChildSerials.length > 0 ? ` with ${record.decommissionedChildSerials.length} packed child unit(s)` : ""
        }.`,
      );
      setUnitSerial("");
      setReason("");
      setNotes("");
      void queryClient.invalidateQueries({ queryKey: ["trace"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Decommission Register"
        subtitle="Controlled end-of-life retirement requires a recorded QC disposition, a witness and an independent approver"
      />

      {!canApprove && (
        <Card>
          <p className="text-sm text-ink-2">Your role can view decommission records but needs trace.decommission.approve to record a decommission.</p>
        </Card>
      )}

      {canApprove && (
        <Card>
          <h2 className="mb-1 text-[15px] font-semibold text-ink">Record decommission</h2>
          <p className="mb-3 text-xs text-muted">
            The unit must already have a QC inspection disposition recorded; its consumed packed children are retired with it and every movement stays reconciled.
          </p>
          <form className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3" onSubmit={submit}>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Unit serial</span>
              <TextInput value={unitSerial} onChange={(event) => setUnitSerial(event.target.value)} placeholder="e.g. DV-2026-000002" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Witness name</span>
              <TextInput value={witnessName} onChange={(event) => setWitnessName(event.target.value)} placeholder="Site supervisor or QA witness" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Approver email</span>
              <TextInput value={approverEmail} onChange={(event) => setApproverEmail(event.target.value)} placeholder="Independent second approver" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Disposition</span>
              <Select value={disposition} onChange={(event) => setDisposition(event.target.value)}>
                <option value="scrap">Scrap</option>
                <option value="refurbish">Refurbish</option>
                <option value="return">Return to supplier</option>
                <option value="disposal">Disposal</option>
              </Select>
            </label>
            <label className="block text-sm sm:col-span-2">
              <span className="mb-1 block text-ink-2">Reason</span>
              <TextInput value={reason} onChange={(event) => setReason(event.target.value)} placeholder="Why is the unit being retired?" />
            </label>
            <label className="block text-sm sm:col-span-2 xl:col-span-2">
              <span className="mb-1 block text-ink-2">Notes (optional)</span>
              <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Disposal reference or salvage notes" />
            </label>
            <div className="flex items-end">
              <Button type="submit" variant="danger" disabled={busy}>
                {busy ? "Recording…" : "Record decommission"}
              </Button>
            </div>
          </form>
          <div className="mt-3 space-y-2">
            <ErrorText message={error} />
            <SuccessText message={success} />
            {lastRecord && (
              <div className="rounded-md border border-line bg-paper/60 p-3 text-xs text-muted">
                Recorded {lastRecord.unitSerial} · {humanize(lastRecord.unitType)} · witness {lastRecord.witnessName} · approver {lastRecord.approverEmail} · final stage{" "}
                {humanize(lastRecord.finalStageCode)} · {formatDateTime(lastRecord.decommissionedAt)}
                {lastRecord.decommissionedChildSerials.length > 0 && (
                  <span className="mt-1 block font-mono text-[10px] text-ink-2">Children: {lastRecord.decommissionedChildSerials.join(", ")}</span>
                )}
              </div>
            )}
          </div>
        </Card>
      )}

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Decommission records</h2>
            <p className="mt-0.5 text-xs text-muted">Audit-backed register of retired units with witness and approver evidence</p>
          </div>
          <Badge tone={list.length > 0 ? "warn" : "neutral"}>{list.length} record{list.length === 1 ? "" : "s"}</Badge>
        </div>
        {records.isLoading && <LoadingText />}
        {records.isError && <ErrorText message={errorMessage(records.error)} />}
        {records.data && (
          <Table>
            <THead>
              <Th>Unit</Th>
              <Th>Disposition</Th>
              <Th>Witness</Th>
              <Th>Approver</Th>
              <Th>Reason</Th>
              <Th>Final stage</Th>
              <Th>Decommissioned</Th>
            </THead>
            <TBody>
              {list.length === 0 && <EmptyRow colSpan={7} message="No units have been decommissioned yet." />}
              {list.map((record) => (
                <Tr key={record.id}>
                  <Td>
                    <div className="font-mono text-xs font-semibold text-ink">{record.unitSerial}</div>
                    <div className="mt-0.5 text-[11px] text-muted">{humanize(record.unitType)}</div>
                  </Td>
                  <Td>
                    <Badge tone={statusTone(record.disposition)}>{humanize(record.disposition)}</Badge>
                  </Td>
                  <Td className="text-xs">{record.witnessName}</Td>
                  <Td className="text-xs">{record.approverEmail}</Td>
                  <Td className="max-w-[240px] text-[11px] text-muted">
                    {record.reason}
                    {record.notes && <div className="mt-0.5">{record.notes}</div>}
                  </Td>
                  <Td className="text-xs">{humanize(record.finalStageCode)}</Td>
                  <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(record.decommissionedAt)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>
    </div>
  );
}
