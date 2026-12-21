import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess, PermissionGate } from "../components/PermissionGate";
import { Button, Card, ErrorText, LoadingText, Modal, PageHeader, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type AuditEventPage,
  type AuditEventResponse,
  type AuditVerifyResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime, formatJson } from "../lib/format";

const pageSize = 25;

type Filters = {
  action: string;
  entityType: string;
  actorUserId: string;
  from: string;
  to: string;
  page: number;
};

const emptyDraft = { action: "", entityType: "", actorUserId: "", from: "", to: "" };

export function AuditPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("audit.read")) {
    return <NoAccess permission="audit.read" />;
  }
  return <AuditContent />;
}

function AuditContent() {
  const [draft, setDraft] = useState(emptyDraft);
  const [filters, setFilters] = useState<Filters>({ ...emptyDraft, page: 1 });
  const [selected, setSelected] = useState<AuditEventResponse | null>(null);
  const [verifyBusy, setVerifyBusy] = useState(false);
  const [verifyResult, setVerifyResult] = useState<AuditVerifyResponse | null>(null);
  const [verifyError, setVerifyError] = useState<string | null>(null);

  const events = useQuery({
    queryKey: ["audit-events", filters],
    queryFn: () =>
      unwrap<AuditEventPage>(
        api.GET("/api/v1/audit/events", {
          params: {
            query: {
              action: filters.action || undefined,
              entityType: filters.entityType || undefined,
              actorUserId: filters.actorUserId || undefined,
              from: filters.from ? new Date(filters.from).toISOString() : undefined,
              to: filters.to ? new Date(filters.to).toISOString() : undefined,
              page: filters.page,
              pageSize,
            },
          },
        }),
      ),
  });

  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFilters({ ...draft, page: 1 });
  }

  function resetFilters() {
    setDraft(emptyDraft);
    setFilters({ ...emptyDraft, page: 1 });
  }

  function changePage(nextPage: number) {
    setFilters((current) => ({ ...current, page: nextPage }));
  }

  async function verifyChain() {
    setVerifyBusy(true);
    setVerifyError(null);
    try {
      const result = await unwrap<AuditVerifyResponse>(api.POST("/api/v1/audit/verify", {}));
      setVerifyResult(result);
    } catch (caught) {
      setVerifyResult(null);
      setVerifyError(errorMessage(caught));
    } finally {
      setVerifyBusy(false);
    }
  }

  const total = Number(events.data?.total ?? 0);
  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  return (
    <div className="space-y-5">
      <PageHeader
        title="Audit Explorer"
        subtitle="Append-only, hash-chained audit trail"
        actions={
          <PermissionGate permission="audit.verify">
            <Button onClick={() => void verifyChain()} disabled={verifyBusy}>
              {verifyBusy ? "Verifying…" : "Verify chain"}
            </Button>
          </PermissionGate>
        }
      />

      {verifyResult && (
        <div
          className={`rounded-xl border p-4 ${
            verifyResult.verified ? "border-success/20 bg-success-soft text-success" : "border-danger/20 bg-danger/5 text-danger"
          }`}
        >
          {verifyResult.verified ? (
            <>
              <p className="font-semibold">Chain verified</p>
              <p className="mt-1 font-mono text-xs">
                {verifyResult.eventCount} events · last #{verifyResult.lastEventId} · head {verifyResult.headHash.slice(0, 24)}… · checked{" "}
                {formatDateTime(verifyResult.checkedAt)}
              </p>
            </>
          ) : (
            <>
              <p className="font-semibold">Chain broken</p>
              <p className="mt-1 text-xs">
                Event #{verifyResult.firstBrokenEventId}: {verifyResult.reason}. Verified up to #{verifyResult.lastEventId}.
              </p>
            </>
          )}
        </div>
      )}
      <ErrorText message={verifyError} />

      <Card title="Filters">
        <form className="grid gap-3 md:grid-cols-5" onSubmit={applyFilters}>
          <label className="block text-xs">
            <span className="mb-1 block text-ink-2">Action</span>
            <TextInput value={draft.action} onChange={(event) => setDraft({ ...draft, action: event.target.value })} placeholder="role.created" />
          </label>
          <label className="block text-xs">
            <span className="mb-1 block text-ink-2">Entity type</span>
            <TextInput value={draft.entityType} onChange={(event) => setDraft({ ...draft, entityType: event.target.value })} placeholder="role" />
          </label>
          <label className="block text-xs">
            <span className="mb-1 block text-ink-2">Actor user id</span>
            <TextInput
              value={draft.actorUserId}
              onChange={(event) => setDraft({ ...draft, actorUserId: event.target.value })}
              placeholder="uuid"
            />
          </label>
          <label className="block text-xs">
            <span className="mb-1 block text-ink-2">From</span>
            <TextInput type="datetime-local" value={draft.from} onChange={(event) => setDraft({ ...draft, from: event.target.value })} />
          </label>
          <label className="block text-xs">
            <span className="mb-1 block text-ink-2">To</span>
            <TextInput type="datetime-local" value={draft.to} onChange={(event) => setDraft({ ...draft, to: event.target.value })} />
          </label>
          <div className="flex items-center gap-2 md:col-span-5">
            <Button type="submit">Apply filters</Button>
            <Button variant="secondary" onClick={resetFilters}>
              Reset
            </Button>
          </div>
        </form>
      </Card>

      <Card title={`Audit events (${total})`}>
        <div className="space-y-3">
          {events.isLoading && <LoadingText />}
          {events.isError && <ErrorText message={errorMessage(events.error)} />}
          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="text-muted">
                <tr>
                  <th className="py-1.5 pr-3">#</th>
                  <th className="py-1.5 pr-3">Time</th>
                  <th className="py-1.5 pr-3">Actor</th>
                  <th className="py-1.5 pr-3">Action</th>
                  <th className="py-1.5 pr-3">Entity</th>
                  <th className="py-1.5 pr-3">IP</th>
                  <th className="py-1.5">Event hash</th>
                </tr>
              </thead>
              <tbody>
                {events.data?.items.map((item) => (
                  <tr
                    key={item.id}
                    className="cursor-pointer border-t border-line hover:bg-paper"
                    onClick={() => setSelected(item)}
                  >
                    <td className="py-2 pr-3 font-mono">{item.id}</td>
                    <td className="whitespace-nowrap py-2 pr-3">{formatDateTime(item.occurredAt)}</td>
                    <td className="py-2 pr-3">
                      <div>{item.actorRole ?? "—"}</div>
                      <div className="font-mono text-[10px] text-muted">{item.actorUserId ? item.actorUserId.slice(0, 8) : "system"}</div>
                    </td>
                    <td className="py-2 pr-3 font-mono">{item.action}</td>
                    <td className="py-2 pr-3">
                      <div>{item.entityType}</div>
                      <div className="max-w-[160px] truncate font-mono text-[10px] text-muted" title={item.entityId}>
                        {item.entityId}
                      </div>
                    </td>
                    <td className="py-2 pr-3 font-mono">{item.ip ?? "—"}</td>
                    <td className="py-2 font-mono" title={item.eventHash}>
                      {item.eventHash.slice(0, 12)}…
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {events.data && events.data.items.length === 0 && <p className="text-sm text-muted">No audit events match the filters.</p>}
          <div className="flex items-center justify-between gap-3 text-xs text-muted">
            <span>
              Page {Math.min(filters.page, totalPages)} of {totalPages} · {total} events
            </span>
            <div className="flex gap-2">
              <Button variant="secondary" onClick={() => changePage(filters.page - 1)} disabled={filters.page <= 1}>
                Previous
              </Button>
              <Button variant="secondary" onClick={() => changePage(filters.page + 1)} disabled={filters.page >= totalPages}>
                Next
              </Button>
            </div>
          </div>
        </div>
      </Card>

      <Modal open={Boolean(selected)} title={selected ? `Event #${selected.id} — ${selected.action}` : "Event"} onClose={() => setSelected(null)} footer={<Button onClick={() => setSelected(null)}>Close</Button>}>
        {selected && (
          <div className="space-y-3">
            <dl className="grid grid-cols-2 gap-x-3 gap-y-1.5 text-xs">
              <div><dt className="text-muted">Occurred at</dt><dd>{formatDateTime(selected.occurredAt)}</dd></div>
              <div><dt className="text-muted">Actor role</dt><dd>{selected.actorRole ?? "—"}</dd></div>
              <div><dt className="text-muted">Actor user id</dt><dd className="break-all font-mono">{selected.actorUserId ?? "—"}</dd></div>
              <div><dt className="text-muted">Correlation id</dt><dd className="break-all font-mono">{selected.correlationId}</dd></div>
              <div><dt className="text-muted">Entity</dt><dd className="break-all font-mono">{selected.entityType} / {selected.entityId}</dd></div>
              <div><dt className="text-muted">IP</dt><dd className="font-mono">{selected.ip ?? "—"}</dd></div>
              <div className="col-span-2"><dt className="text-muted">User agent</dt><dd className="break-all">{selected.userAgent ?? "—"}</dd></div>
              <div className="col-span-2"><dt className="text-muted">Previous hash</dt><dd className="break-all font-mono text-[11px]">{selected.prevHash}</dd></div>
              <div className="col-span-2"><dt className="text-muted">Event hash</dt><dd className="break-all font-mono text-[11px]">{selected.eventHash}</dd></div>
            </dl>
            <div className="grid gap-3 md:grid-cols-2">
              <div>
                <div className="mb-1 text-xs font-semibold text-ink-2">Before</div>
                <pre className="max-h-60 overflow-auto rounded-md border border-line bg-paper p-2 font-mono text-[11px]">{formatJson(selected.before)}</pre>
              </div>
              <div>
                <div className="mb-1 text-xs font-semibold text-ink-2">After</div>
                <pre className="max-h-60 overflow-auto rounded-md border border-line bg-paper p-2 font-mono text-[11px]">{formatJson(selected.after)}</pre>
              </div>
            </div>
          </div>
        )}
      </Modal>
    </div>
  );
}
