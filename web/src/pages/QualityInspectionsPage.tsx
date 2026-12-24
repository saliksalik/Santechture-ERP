import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextArea, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type DefectCodeResponse,
  type InspectionResponse,
  type InspectionTemplateResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, statusTone } from "../lib/ops";

type ResultRow = { checkPoint: string; result: string; measuredValue: string; notes: string };

export function QualityInspectionsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("quality.inspection.record") ||
    hasPermission("quality.master.manage") ||
    hasPermission("quality.ncm.manage") ||
    hasPermission("quality.analytics.read");
  if (!allowed) {
    return <NoAccess permission="quality.inspection.record" />;
  }
  return <InspectionsContent />;
}

function InspectionsContent() {
  const { hasPermission } = useAuth();
  const canRecord = hasPermission("quality.inspection.record");
  const queryClient = useQueryClient();

  const [unitSerial, setUnitSerial] = useState("");
  const [stageCode, setStageCode] = useState("TESTING");
  const [templateId, setTemplateId] = useState("");
  const [defectCodeId, setDefectCodeId] = useState("");
  const [notes, setNotes] = useState("");
  const [rows, setRows] = useState<ResultRow[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [disposing, setDisposing] = useState<InspectionResponse | null>(null);

  const templates = useQuery({
    queryKey: ["quality", "templates"],
    queryFn: () => unwrap<InspectionTemplateResponse[]>(api.GET("/api/v1/quality/templates")),
  });
  const defectCodes = useQuery({
    queryKey: ["quality", "defect-codes"],
    queryFn: () => unwrap<DefectCodeResponse[]>(api.GET("/api/v1/quality/defect-codes")),
  });
  const inspections = useQuery({
    queryKey: ["quality", "inspections"],
    queryFn: () => unwrap<InspectionResponse[]>(api.GET("/api/v1/quality/inspections")),
    refetchInterval: 20_000,
  });

  const templateList = templates.data ?? [];
  const defectList = defectCodes.data ?? [];
  const inspectionList = inspections.data ?? [];
  const selectedTemplate = templateList.find((template) => template.id === templateId) ?? null;

  useEffect(() => {
    if (!selectedTemplate) {
      return;
    }
    setRows(
      [...selectedTemplate.items]
        .sort((a, b) => Number(a.sequence) - Number(b.sequence))
        .map((item) => ({ checkPoint: item.checkPoint, result: "pass", measuredValue: "", notes: "" })),
    );
    if (selectedTemplate.stageCode) {
      setStageCode(selectedTemplate.stageCode.toUpperCase());
    }
  }, [selectedTemplate]);

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["quality"] });
    void queryClient.invalidateQueries({ queryKey: ["trace"] });
  }

  function updateRow(index: number, patch: Partial<ResultRow>) {
    setRows((current) => current.map((row, rowIndex) => (rowIndex === index ? { ...row, ...patch } : row)));
  }

  async function submitInspection(event: FormEvent) {
    event.preventDefault();
    if (!unitSerial.trim() || !stageCode.trim()) {
      setError("Unit serial and stage code are required.");
      return;
    }
    if (rows.length === 0) {
      setError("Select a template with checklist items or results cannot be empty.");
      return;
    }
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const created = await unwrap<InspectionResponse>(
        api.POST("/api/v1/quality/inspections", {
          body: {
            unitSerial: unitSerial.trim().toUpperCase(),
            stageCode: stageCode.trim().toUpperCase(),
            templateId: templateId || null,
            defectCodeId: defectCodeId || null,
            notes: notes.trim() || null,
            evidenceName: null,
            results: rows.map((row) => ({
              checkPoint: row.checkPoint,
              result: row.result,
              measuredValue: row.measuredValue.trim() || null,
              notes: row.notes.trim() || null,
            })),
          },
        }),
      );
      setSuccess(`Inspection ${created.inspectionNo} recorded for ${created.unitSerial} at ${humanize(created.stageCode)} - record a disposition to clear or block the QC gate.`);
      setUnitSerial("");
      setNotes("");
      setDefectCodeId("");
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Quality Inspections"
        subtitle="Stage checklists, pass/fail results and QC dispositions - an accepted disposition clears the TESTING gate; block/reject auto-raises an NCM"
      />

      <div className="grid gap-5 xl:grid-cols-[1.4fr_1fr]">
        {canRecord && (
          <Card title="Record inspection">
            <form className="grid gap-3 sm:grid-cols-2" onSubmit={submitInspection}>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Unit serial</span>
                <TextInput value={unitSerial} onChange={(event) => setUnitSerial(event.target.value)} placeholder="e.g. DV-2026-000001" />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Stage code</span>
                <TextInput value={stageCode} onChange={(event) => setStageCode(event.target.value)} placeholder="TESTING" />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Inspection template</span>
                <Select value={templateId} onChange={(event) => setTemplateId(event.target.value)}>
                  <option value="">Select template…</option>
                  {templateList.filter((template) => template.isActive).map((template) => (
                    <option key={template.id} value={template.id}>
                      {template.code} · {template.name} ({template.stageCode})
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Defect code (optional)</span>
                <Select value={defectCodeId} onChange={(event) => setDefectCodeId(event.target.value)}>
                  <option value="">No defect</option>
                  {defectList.filter((code) => code.isActive).map((code) => (
                    <option key={code.id} value={code.id}>
                      {code.code} · {code.name} ({humanize(code.severity)})
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm sm:col-span-2">
                <span className="mb-1 block text-ink-2">Notes</span>
                <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Inspector remarks" />
              </label>

              {rows.length > 0 && (
                <div className="sm:col-span-2">
                  <div className="mb-1.5 text-sm text-ink-2">Checklist results</div>
                  <div className="space-y-2">
                    {rows.map((row, index) => (
                      <div key={row.checkPoint} className="grid gap-2 rounded-md border border-line bg-paper/50 p-2.5 sm:grid-cols-[1.4fr_auto_1fr_1fr]">
                        <div className="self-center text-xs font-medium text-ink">{row.checkPoint}</div>
                        <Select value={row.result} onChange={(event) => updateRow(index, { result: event.target.value })} className="w-28">
                          <option value="pass">Pass</option>
                          <option value="fail">Fail</option>
                          <option value="na">N/A</option>
                        </Select>
                        <TextInput value={row.measuredValue} onChange={(event) => updateRow(index, { measuredValue: event.target.value })} placeholder="Measured value" />
                        <TextInput value={row.notes} onChange={(event) => updateRow(index, { notes: event.target.value })} placeholder="Row notes" />
                      </div>
                    ))}
                  </div>
                </div>
              )}

              <div className="sm:col-span-2">
                <Button type="submit" disabled={busy}>
                  {busy ? "Recording…" : "Record inspection"}
                </Button>
              </div>
            </form>
            <div className="mt-3 space-y-2">
              <ErrorText message={error} />
              <SuccessText message={success} />
            </div>
          </Card>
        )}

        <Card title="Masters">
          <div className="space-y-4">
            <div>
              <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">Inspection templates</div>
              {templates.isLoading && <LoadingText />}
              {templates.data && (
                <div className="space-y-2">
                  {templateList.map((template) => (
                    <div key={template.id} className="rounded-md border border-line bg-paper/50 p-2.5 text-xs">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="font-mono font-semibold text-ink">{template.code}</span>
                        <Badge tone="neutral">{template.stageCode}</Badge>
                        <span className="text-muted">{template.items.length} checkpoints</span>
                      </div>
                      <div className="mt-1 text-[11px] text-muted">{template.name}</div>
                      <div className="mt-1 text-[11px] text-muted">
                        {[...template.items]
                          .sort((a, b) => Number(a.sequence) - Number(b.sequence))
                          .map((item) => item.checkPoint)
                          .join(" · ")}
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
            <div>
              <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">Defect codes</div>
              {defectCodes.data && (
                <div className="flex flex-wrap gap-1.5">
                  {defectList.map((code) => (
                    <Badge key={code.id} tone={statusTone(code.severity)}>
                      {code.code} · {humanize(code.severity)}
                    </Badge>
                  ))}
                </div>
              )}
            </div>
          </div>
        </Card>
      </div>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Inspection history</h2>
            <p className="mt-0.5 text-xs text-muted">Inspections without a disposition do not clear the QC gate; block and reject dispositions raise an NCM automatically</p>
          </div>
          <Badge>{inspectionList.length} inspection{inspectionList.length === 1 ? "" : "s"}</Badge>
        </div>
        {inspections.isLoading && <LoadingText />}
        {inspections.isError && <ErrorText message={errorMessage(inspections.error)} />}
        {inspections.data && (
          <Table>
            <THead>
              <Th>Inspection</Th>
              <Th>Unit / stage</Th>
              <Th>Results</Th>
              <Th>Disposition</Th>
              <Th>NCM</Th>
              <Th>Inspector / time</Th>
              <Th>Actions</Th>
            </THead>
            <TBody>
              {inspectionList.length === 0 && <EmptyRow colSpan={7} message="No inspections recorded yet." />}
              {inspectionList.map((inspection) => {
                const failed = inspection.results.filter((result) => result.result === "fail").length;
                return (
                  <Tr key={inspection.id}>
                    <Td>
                      <div className="font-mono text-xs font-semibold text-ink">{inspection.inspectionNo}</div>
                      <div className="mt-0.5 text-[11px] text-muted">{inspection.templateCode ?? "Ad-hoc"}</div>
                    </Td>
                    <Td className="text-xs">
                      <div className="font-mono text-[11px] font-semibold text-ink">{inspection.unitSerial}</div>
                      <div className="mt-0.5 text-[11px] text-muted">{humanize(inspection.stageCode)}</div>
                    </Td>
                    <Td className="text-xs">
                      <span className="text-success">{inspection.results.filter((result) => result.result === "pass").length} pass</span>
                      {failed > 0 && <span className="ml-1.5 font-semibold text-danger">{failed} fail</span>}
                      <div className="mt-0.5 text-[11px] text-muted">
                        {inspection.results
                          .map((result) => `${result.checkPoint}: ${result.result}${result.measuredValue ? ` (${result.measuredValue})` : ""}`)
                          .join(" · ")}
                      </div>
                    </Td>
                    <Td>
                      {inspection.disposition ? (
                        <Badge tone={statusTone(inspection.disposition)}>{humanize(inspection.disposition)}</Badge>
                      ) : (
                        <Badge tone="warn">Pending</Badge>
                      )}
                    </Td>
                    <Td className="font-mono text-[11px] text-ink-2">{inspection.ncmNo ?? "-"}</Td>
                    <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(inspection.inspectedAt)}</Td>
                    <Td>
                      {canRecord && !inspection.disposition ? (
                        <Button size="sm" variant="secondary" onClick={() => setDisposing(inspection)}>
                          Disposition
                        </Button>
                      ) : (
                        <span className="text-[11px] text-muted">{inspection.disposition ? "Recorded" : "View only"}</span>
                      )}
                    </Td>
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
      </Card>

      {disposing && (
        <DispositionModal
          inspection={disposing}
          defectCodes={defectList}
          onClose={() => setDisposing(null)}
          onDone={(message) => {
            setDisposing(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function DispositionModal({
  inspection,
  defectCodes,
  onClose,
  onDone,
}: {
  inspection: InspectionResponse;
  defectCodes: DefectCodeResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [disposition, setDisposition] = useState("accept");
  const [defectCodeId, setDefectCodeId] = useState(inspection.defectCodeId ?? "");
  const [notes, setNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const updated = await unwrap<InspectionResponse>(
        api.POST("/api/v1/quality/inspections/{id}/disposition", {
          params: { path: { id: inspection.id } },
          body: {
            disposition,
            notes: notes.trim() || null,
            defectCodeId: defectCodeId || null,
          },
        }),
      );
      onDone(
        updated.ncmNo
          ? `Disposition ${humanize(updated.disposition ?? "")} recorded for ${updated.inspectionNo}; NCM ${updated.ncmNo} raised.`
          : `Disposition ${humanize(updated.disposition ?? "")} recorded for ${updated.inspectionNo}.`,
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
      title={`Disposition - ${inspection.inspectionNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Record disposition"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {inspection.unitSerial} at {humanize(inspection.stageCode)} · {inspection.results.filter((result) => result.result === "fail").length} failed checkpoint(s)
      </p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Disposition</span>
          <Select value={disposition} onChange={(event) => setDisposition(event.target.value)}>
            <option value="accept">Accept - clears QC gate</option>
            <option value="rework">Rework</option>
            <option value="block">Block - raises NCM</option>
            <option value="reject">Reject - raises NCM</option>
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Defect code</span>
          <Select value={defectCodeId} onChange={(event) => setDefectCodeId(event.target.value)}>
            <option value="">Unclassified</option>
            {defectCodes.map((code) => (
              <option key={code.id} value={code.id}>
                {code.code} · {code.name}
              </option>
            ))}
          </Select>
        </label>
      </div>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Notes</span>
        <TextArea rows={3} value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Disposition rationale" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}
