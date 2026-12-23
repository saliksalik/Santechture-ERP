import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextArea, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type CapaActionResponse,
  type DefectCodeResponse,
  type NcmResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { dateOnly, humanize, statusTone, todayIso } from "../lib/ops";

export function QualityNcmPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("quality.ncm.manage") ||
    hasPermission("quality.inspection.record") ||
    hasPermission("quality.master.manage") ||
    hasPermission("quality.analytics.read");
  if (!allowed) {
    return <NoAccess permission="quality.ncm.manage" />;
  }
  return <NcmContent />;
}

function NcmContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("quality.ncm.manage");
  const queryClient = useQueryClient();
  const [newOpen, setNewOpen] = useState(false);
  const [capaNcm, setCapaNcm] = useState<NcmResponse | null>(null);
  const [closingCapa, setClosingCapa] = useState<{ ncm: NcmResponse; capa: CapaActionResponse } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const ncms = useQuery({
    queryKey: ["quality", "ncm"],
    queryFn: () => unwrap<NcmResponse[]>(api.GET("/api/v1/quality/ncm")),
    refetchInterval: 20_000,
  });
  const defectCodes = useQuery({
    queryKey: ["quality", "defect-codes"],
    queryFn: () => unwrap<DefectCodeResponse[]>(api.GET("/api/v1/quality/defect-codes")),
  });

  const list = ncms.data ?? [];
  const defects = defectCodes.data ?? [];
  const openCount = list.filter((ncm) => ncm.status !== "closed").length;
  const openCapas = list.reduce((total, ncm) => total + ncm.capas.filter((capa) => capa.status !== "closed").length, 0);

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["quality"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="NCM / CAPA"
        subtitle="Non-conformance reports raised by quality and audits, with corrective/preventive actions and evidence-backed closure"
        actions={
          canManage ? (
            <Button onClick={() => setNewOpen(true)}>New NCM</Button>
          ) : undefined
        }
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="flex flex-wrap gap-2">
        <Badge tone={openCount > 0 ? "warn" : "good"}>{openCount} open NCM{openCount === 1 ? "" : "s"}</Badge>
        <Badge tone={openCapas > 0 ? "warn" : "good"}>{openCapas} open CAPA{openCapas === 1 ? "" : "s"}</Badge>
        <Badge>{list.length} total</Badge>
      </div>

      {ncms.isLoading && <LoadingText />}
      {ncms.isError && <ErrorText message={errorMessage(ncms.error)} />}
      {ncms.data && list.length === 0 && (
        <Card>
          <p className="text-sm text-muted">No non-conformance reports yet. Blocking or rejecting an inspection raises one automatically.</p>
        </Card>
      )}
      {list.map((ncm) => (
        <Card key={ncm.id}>
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <div className="flex flex-wrap items-center gap-2">
                <span className="font-mono text-sm font-semibold text-ink">{ncm.ncmNo}</span>
                <Badge tone={statusTone(ncm.status)}>{humanize(ncm.status)}</Badge>
                {ncm.defectCode && <Badge tone={statusTone(ncm.defectName ? "major" : "minor")}>{ncm.defectCode}</Badge>}
                {!ncm.defectCode && <Badge tone="neutral">Unclassified</Badge>}
              </div>
              <h3 className="mt-1.5 text-sm font-semibold text-ink">{ncm.title}</h3>
              {ncm.description && <p className="mt-1 text-xs text-muted">{ncm.description}</p>}
              {ncm.rootCause && <p className="mt-1 text-xs text-muted">Root cause: {ncm.rootCause}</p>}
              <p className="mt-1.5 text-[11px] text-muted">
                {ncm.unitSerial ? `Unit ${ncm.unitSerial}` : "No unit"}
                {ncm.stageCode ? ` · ${humanize(ncm.stageCode)}` : ""}
                {ncm.inspectionNo ? ` · inspection ${ncm.inspectionNo}` : ""}
                {ncm.owner ? ` · owner ${ncm.owner}` : ""} · raised {formatDateTime(ncm.raisedAt)}
                {ncm.closedAt ? ` · closed ${formatDateTime(ncm.closedAt)}` : ""}
              </p>
            </div>
            {canManage && (
              <Button size="sm" variant="secondary" onClick={() => setCapaNcm(ncm)}>
                Add CAPA
              </Button>
            )}
          </div>

          <div className="mt-4">
            <div className="mb-1.5 text-[11px] font-semibold uppercase tracking-wide text-muted">CAPA actions ({ncm.capas.length})</div>
            {ncm.capas.length === 0 ? (
              <p className="text-xs text-muted">No CAPA actions yet. An NCM closes when all its CAPA actions are closed.</p>
            ) : (
              <Table>
                <THead>
                  <Th>CAPA</Th>
                  <Th>Type</Th>
                  <Th>Description / root cause</Th>
                  <Th>Owner</Th>
                  <Th>Due</Th>
                  <Th>Status</Th>
                  <Th>Evidence / notes</Th>
                  <Th>Actions</Th>
                </THead>
                <TBody>
                  {ncm.capas.map((capa) => (
                    <Tr key={capa.id}>
                      <Td className="font-mono text-[11px] font-semibold text-ink">{capa.capaNo}</Td>
                      <Td>
                        <Badge tone={capa.actionType === "corrective" ? "warn" : "neutral"}>{humanize(capa.actionType)}</Badge>
                      </Td>
                      <Td className="max-w-[260px] text-xs">
                        <div>{capa.description}</div>
                        {capa.rootCause && <div className="mt-0.5 text-[11px] text-muted">Root cause: {capa.rootCause}</div>}
                      </Td>
                      <Td className="text-xs">{capa.owner}</Td>
                      <Td className="whitespace-nowrap text-xs">{dateOnly(capa.dueDate)}</Td>
                      <Td>
                        <Badge tone={statusTone(capa.status)}>{humanize(capa.status)}</Badge>
                      </Td>
                      <Td className="max-w-[200px] text-[11px] text-muted">
                        {capa.evidenceName && <div className="font-mono">{capa.evidenceName}</div>}
                        {capa.closureNotes && <div>{capa.closureNotes}</div>}
                        {!capa.evidenceName && !capa.closureNotes && "—"}
                      </Td>
                      <Td>
                        {canManage && capa.status !== "closed" ? (
                          <Button size="sm" variant="secondary" onClick={() => setClosingCapa({ ncm, capa })}>
                            Close
                          </Button>
                        ) : (
                          <span className="text-[11px] text-muted">{capa.status === "closed" ? formatDateTime(capa.closedAt) : "View only"}</span>
                        )}
                      </Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
            )}
          </div>
        </Card>
      ))}

      {newOpen && (
        <NewNcmModal
          defects={defects}
          onClose={() => setNewOpen(false)}
          onDone={(message) => {
            setNewOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {capaNcm && (
        <AddCapaModal
          ncm={capaNcm}
          onClose={() => setCapaNcm(null)}
          onDone={(message) => {
            setCapaNcm(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {closingCapa && (
        <CloseCapaModal
          ncm={closingCapa.ncm}
          capa={closingCapa.capa}
          onClose={() => setClosingCapa(null)}
          onDone={(message) => {
            setClosingCapa(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function NewNcmModal({
  defects,
  onClose,
  onDone,
}: {
  defects: DefectCodeResponse[];
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [unitSerial, setUnitSerial] = useState("");
  const [stageCode, setStageCode] = useState("");
  const [defectCodeId, setDefectCodeId] = useState("");
  const [owner, setOwner] = useState("");
  const [rootCause, setRootCause] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!title.trim()) {
      setError("Title is required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<NcmResponse>(
        api.POST("/api/v1/quality/ncm", {
          body: {
            title: title.trim(),
            description: description.trim() || null,
            inspectionId: null,
            unitSerial: unitSerial.trim() || null,
            stageCode: stageCode.trim() || null,
            defectCodeId: defectCodeId || null,
            owner: owner.trim() || null,
            rootCause: rootCause.trim() || null,
          },
        }),
      );
      onDone(`NCM ${created.ncmNo} raised.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New non-conformance"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="new-ncm-form" disabled={busy}>
            {busy ? "Saving…" : "Raise NCM"}
          </Button>
        </>
      }
    >
      <form id="new-ncm-form" className="grid gap-3 sm:grid-cols-2" onSubmit={submit}>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Title</span>
          <TextInput value={title} onChange={(event) => setTitle(event.target.value)} placeholder="Short non-conformance summary" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Description</span>
          <TextInput value={description} onChange={(event) => setDescription(event.target.value)} placeholder="What happened and where" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Unit serial (optional)</span>
          <TextInput value={unitSerial} onChange={(event) => setUnitSerial(event.target.value)} placeholder="Affected serial" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Stage code (optional)</span>
          <TextInput value={stageCode} onChange={(event) => setStageCode(event.target.value)} placeholder="TESTING" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Defect code</span>
          <Select value={defectCodeId} onChange={(event) => setDefectCodeId(event.target.value)}>
            <option value="">Unclassified</option>
            {defects.map((code) => (
              <option key={code.id} value={code.id}>
                {code.code} · {code.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Owner</span>
          <TextInput value={owner} onChange={(event) => setOwner(event.target.value)} placeholder="Responsible person or team" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Root cause (optional)</span>
          <TextInput value={rootCause} onChange={(event) => setRootCause(event.target.value)} placeholder="Initial root cause assessment" />
        </label>
      </form>
      <ErrorText message={error} />
    </Modal>
  );
}

function AddCapaModal({
  ncm,
  onClose,
  onDone,
}: {
  ncm: NcmResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [actionType, setActionType] = useState("corrective");
  const [description, setDescription] = useState("");
  const [rootCause, setRootCause] = useState("");
  const [owner, setOwner] = useState("");
  const [dueDate, setDueDate] = useState(todayIso());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!description.trim() || !owner.trim()) {
      setError("Description and owner are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      await unwrap<NcmResponse>(
        api.POST("/api/v1/quality/ncm/{id}/capa", {
          params: { path: { id: ncm.id } },
          body: {
            actionType,
            description: description.trim(),
            rootCause: rootCause.trim() || null,
            owner: owner.trim(),
            dueDate,
          },
        }),
      );
      onDone(`CAPA action added to ${ncm.ncmNo}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Add CAPA — ${ncm.ncmNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Add CAPA"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Action type</span>
          <Select value={actionType} onChange={(event) => setActionType(event.target.value)}>
            <option value="corrective">Corrective</option>
            <option value="preventive">Preventive</option>
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Owner</span>
          <TextInput value={owner} onChange={(event) => setOwner(event.target.value)} placeholder="Responsible person or team" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Description</span>
          <TextInput value={description} onChange={(event) => setDescription(event.target.value)} placeholder="Action to correct or prevent recurrence" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Root cause</span>
          <TextInput value={rootCause} onChange={(event) => setRootCause(event.target.value)} placeholder="Root cause analysis summary" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Due date</span>
          <TextInput type="date" value={dueDate} onChange={(event) => setDueDate(event.target.value)} />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}

function CloseCapaModal({
  ncm,
  capa,
  onClose,
  onDone,
}: {
  ncm: NcmResponse;
  capa: CapaActionResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const [evidenceName, setEvidenceName] = useState("");
  const [closureNotes, setClosureNotes] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!evidenceName.trim() && !closureNotes.trim()) {
      setError("Provide an evidence file name or closure notes.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const updated = await unwrap<NcmResponse>(
        api.POST("/api/v1/quality/capa/{id}/close", {
          params: { path: { id: capa.id } },
          body: { evidenceName: evidenceName.trim() || null, closureNotes: closureNotes.trim() || null },
        }),
      );
      onDone(
        updated.status === "closed"
          ? `CAPA ${capa.capaNo} closed; NCM ${updated.ncmNo} is now closed.`
          : `CAPA ${capa.capaNo} closed (${updated.capas.filter((item) => item.status !== "closed").length} CAPA action(s) remain open).`,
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
      title={`Close CAPA — ${capa.capaNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Closing…" : "Close CAPA"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {ncm.ncmNo} · {capa.owner} · due {dateOnly(capa.dueDate)}
      </p>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Evidence file name</span>
        <TextInput value={evidenceName} onChange={(event) => setEvidenceName(event.target.value)} placeholder="e.g. reflash-log.txt" />
      </label>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Closure notes</span>
        <TextArea rows={3} value={closureNotes} onChange={(event) => setClosureNotes(event.target.value)} placeholder="Verification of effectiveness" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}
