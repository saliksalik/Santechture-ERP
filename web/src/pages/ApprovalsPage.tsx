import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Check, MoveLeft, X } from "lucide-react";
import { useState } from "react";

import { NoAccess, PermissionGate } from "../components/PermissionGate";
import { SwipeActions } from "../components/SwipeActions";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, SuccessText, TextArea, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type Schemas,
  type WorkflowInstanceResponse,
  type WorkflowTaskResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime, formatJson } from "../lib/format";

type TaskDialog =
  | { kind: "reject" | "return"; task: WorkflowTaskResponse }
  | { kind: "delegate"; task: WorkflowTaskResponse }
  | { kind: "history"; task: WorkflowTaskResponse };

export function ApprovalsPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("workflow.task.read")) {
    return <NoAccess permission="workflow.task.read" />;
  }
  return <ApprovalsContent />;
}

function ApprovalsContent() {
  const { hasPermission } = useAuth();
  const canAct = hasPermission("workflow.task.act");
  const queryClient = useQueryClient();
  const [title, setTitle] = useState("");
  const [amount, setAmount] = useState("500");
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [submitSuccess, setSubmitSuccess] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [pendingId, setPendingId] = useState<string | null>(null);
  const [dialog, setDialog] = useState<TaskDialog | null>(null);
  const [dialogBusy, setDialogBusy] = useState(false);
  const [dialogError, setDialogError] = useState<string | null>(null);
  const [reason, setReason] = useState("");
  const [delegateEmail, setDelegateEmail] = useState("");
  const [delegateHours, setDelegateHours] = useState("24");
  const [historyInstanceId, setHistoryInstanceId] = useState<string | null>(null);

  const approvals = useQuery({
    queryKey: ["approvals", "me"],
    queryFn: () => unwrap<WorkflowTaskResponse[]>(api.GET("/api/v1/approvals", { params: { query: { assignee: "me" } } })),
  });

  const history = useQuery({
    queryKey: ["workflow-instance", historyInstanceId],
    enabled: Boolean(historyInstanceId),
    queryFn: () =>
      unwrap<WorkflowInstanceResponse>(
        api.GET("/api/v1/workflow-instances/{id}", { params: { path: { id: historyInstanceId ?? "" } } }),
      ),
  });

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["approvals"] });
    void queryClient.invalidateQueries({ queryKey: ["workflow-instance"] });
  }

  async function submitRequest() {
    if (!title.trim()) {
      setSubmitError("Title is required.");
      return;
    }
    setSubmitting(true);
    setSubmitError(null);
    setSubmitSuccess(null);
    try {
      const payload = {
        definitionName: null,
        title: title.trim(),
        documentType: null,
        payload: { amount: Number(amount) || 0 },
      };
      const instance = await unwrap<WorkflowInstanceResponse>(
        api.POST("/api/v1/workflow-instances", { body: payload as unknown as Schemas["SubmitWorkflowRequest"] }),
      );
      setSubmitSuccess(`Request ${instance.documentNo} submitted (status: ${instance.status}).`);
      setTitle("");
      refresh();
    } catch (caught) {
      setSubmitError(errorMessage(caught));
    } finally {
      setSubmitting(false);
    }
  }

  async function approve(task: WorkflowTaskResponse) {
    if (pendingId) {
      return;
    }
    setActionError(null);
    setPendingId(task.id);
    const queryKey = ["approvals", "me"] as const;
    const previous = queryClient.getQueryData<WorkflowTaskResponse[]>(queryKey);
    queryClient.setQueryData<WorkflowTaskResponse[]>(queryKey, (current) => (current ?? []).filter((item) => item.id !== task.id));
    try {
      await unwrap(
        api.POST("/api/v1/approvals/{id}/approve", { params: { path: { id: task.id } }, body: { reason: null } }),
      );
    } catch (caught) {
      if (previous) {
        queryClient.setQueryData(queryKey, previous);
      }
      setActionError(errorMessage(caught));
    } finally {
      setPendingId(null);
      refresh();
    }
  }

  function openDialog(next: TaskDialog) {
    setDialog(next);
    setDialogError(null);
    setReason("");
    setDelegateEmail("");
    setDelegateHours("24");
    if (next.kind === "history") {
      setHistoryInstanceId(next.task.instanceId);
    }
  }

  function closeDialog() {
    setDialog(null);
    setDialogError(null);
    setHistoryInstanceId(null);
  }

  async function submitDialog() {
    if (!dialog || dialog.kind === "history") {
      return;
    }
    setDialogBusy(true);
    setDialogError(null);
    try {
      if (dialog.kind === "delegate") {
        if (!delegateEmail.trim()) {
          throw new Error("Delegate email is required.");
        }
        const hours = Number(delegateHours);
        if (!Number.isFinite(hours) || hours <= 0 || hours > 720) {
          throw new Error("Delegation hours must be between 1 and 720.");
        }
        const validTo = new Date(Date.now() + (hours * 3600 - 60) * 1000).toISOString();
        await unwrap(
          api.POST("/api/v1/approvals/{id}/delegate", {
            params: { path: { id: dialog.task.id } },
            body: { delegateToEmail: delegateEmail.trim(), validTo },
          }),
        );
      } else {
        if (!reason.trim()) {
          throw new Error("A reason is required.");
        }
        const reasonText = reason.trim();
        if (dialog.kind === "reject") {
          await unwrap(
            api.POST("/api/v1/approvals/{id}/reject", {
              params: { path: { id: dialog.task.id } },
              body: { reason: reasonText },
            }),
          );
        } else {
          await unwrap(
            api.POST("/api/v1/approvals/{id}/return", {
              params: { path: { id: dialog.task.id } },
              body: { reason: reasonText },
            }),
          );
        }
      }
      closeDialog();
      refresh();
    } catch (caught) {
      setDialogError(errorMessage(caught));
    } finally {
      setDialogBusy(false);
    }
  }

  const dialogTitle =
    dialog?.kind === "reject"
      ? "Reject task"
      : dialog?.kind === "return"
        ? "Return task"
        : dialog?.kind === "delegate"
          ? "Delegate task"
          : "Request history";

  const dialogFooter =
    dialog?.kind === "history" ? (
      <Button onClick={closeDialog}>Close</Button>
    ) : dialog ? (
      <>
        <Button variant="secondary" onClick={closeDialog} disabled={dialogBusy}>
          Cancel
        </Button>
        <Button variant={dialog.kind === "reject" ? "danger" : "primary"} onClick={() => void submitDialog()} disabled={dialogBusy}>
          {dialogBusy
            ? "Working…"
            : dialog.kind === "reject"
              ? "Reject task"
              : dialog.kind === "return"
                ? "Return task"
                : "Delegate task"}
        </Button>
      </>
    ) : null;

  return (
    <div className="space-y-5">
      <PageHeader title="Approvals Inbox" subtitle="Submit requests and act on open workflow tasks" />
      <div className="grid gap-5 lg:grid-cols-[360px_1fr]">
        <Card title="New request">
          <div className="space-y-3">
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Title</span>
              <TextInput value={title} onChange={(event) => setTitle(event.target.value)} placeholder="e.g. Office chairs purchase" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Amount</span>
              <TextInput type="number" min={0} value={amount} onChange={(event) => setAmount(event.target.value)} />
            </label>
            <p className="text-xs text-muted">Uses the active sample-document workflow definition.</p>
            <ErrorText message={submitError} />
            <SuccessText message={submitSuccess} />
            <Button onClick={() => void submitRequest()} disabled={submitting}>
              {submitting ? "Submitting…" : "Submit request"}
            </Button>
          </div>
        </Card>
        <Card title={`Open tasks (${approvals.data?.length ?? 0})`}>
          <div className="space-y-3">
            <ErrorText message={actionError} />
            {canAct && (approvals.data?.length ?? 0) > 0 && (
              <p className="flex items-center gap-1.5 text-[11px] text-muted">
                <MoveLeft size={13} aria-hidden="true" />
                Swipe left on a task to approve or reject it quickly.
              </p>
            )}
            {approvals.isLoading && <LoadingText />}
            {approvals.isError && <ErrorText message={errorMessage(approvals.error)} />}
            {approvals.data?.length === 0 && (
              <p className="text-sm text-muted">No open tasks assigned to you or matching your permissions.</p>
            )}
            {approvals.data?.map((task) => {
              const isPending = pendingId === task.id;
              return (
                <SwipeActions
                  key={task.id}
                  disabled={isPending}
                  className="border border-line bg-card"
                  contentClassName="bg-paper p-4"
                  actions={
                    canAct
                      ? [
                          {
                            key: "approve",
                            label: "Approve",
                            ariaLabel: `Quick approve ${task.documentNo}`,
                            icon: <Check size={18} aria-hidden="true" />,
                            tone: "approve" as const,
                            onAction: () => void approve(task),
                            disabled: isPending,
                          },
                          {
                            key: "reject",
                            label: "Reject",
                            ariaLabel: `Quick reject ${task.documentNo}`,
                            icon: <X size={18} aria-hidden="true" />,
                            tone: "reject" as const,
                            onAction: () => openDialog({ kind: "reject", task }),
                            disabled: isPending,
                          },
                        ]
                      : []
                  }
                >
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div>
                      <div className="font-mono text-xs text-teal">{task.documentNo}</div>
                      <div className="text-sm font-semibold">{task.title}</div>
                      <div className="text-xs text-muted">
                        Step: {task.stepName} · Requested by {task.requestedByEmail}
                      </div>
                    </div>
                    <div className="flex flex-wrap items-center gap-1.5">
                      <Badge>{task.status}</Badge>
                      {task.isOverdue && <Badge tone="bad">Overdue</Badge>}
                      {task.escalatedAt && <Badge tone="warn">Escalated</Badge>}
                    </div>
                  </div>
                  <div className="mt-2 text-xs text-muted">Due {formatDateTime(task.dueAt)}</div>
                  <div className="mt-3 flex flex-wrap gap-2">
                    <PermissionGate permission="workflow.task.act">
                      <Button onClick={() => void approve(task)} disabled={isPending}>
                        Approve
                      </Button>
                      <Button variant="danger" onClick={() => openDialog({ kind: "reject", task })} disabled={isPending}>
                        Reject
                      </Button>
                      <Button variant="secondary" onClick={() => openDialog({ kind: "return", task })} disabled={isPending}>
                        Return
                      </Button>
                      <Button variant="secondary" onClick={() => openDialog({ kind: "delegate", task })} disabled={isPending}>
                        Delegate
                      </Button>
                    </PermissionGate>
                    <Button variant="ghost" onClick={() => openDialog({ kind: "history", task })}>
                      History
                    </Button>
                  </div>
                </SwipeActions>
              );
            })}
          </div>
        </Card>
      </div>

      <Modal open={Boolean(dialog)} title={dialogTitle} onClose={closeDialog} footer={dialogFooter}>
        {dialog?.kind === "reject" || dialog?.kind === "return" ? (
          <>
            <p className="text-sm text-ink-2">
              {dialog.task.documentNo} - {dialog.task.title}
            </p>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Reason</span>
              <TextArea rows={3} value={reason} onChange={(event) => setReason(event.target.value)} />
            </label>
            <ErrorText message={dialogError} />
          </>
        ) : null}
        {dialog?.kind === "delegate" ? (
          <>
            <p className="text-sm text-ink-2">
              {dialog.task.documentNo} - {dialog.task.title}
            </p>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Delegate to email</span>
              <TextInput
                type="email"
                value={delegateEmail}
                onChange={(event) => setDelegateEmail(event.target.value)}
                placeholder="colleague@santechture.local"
              />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Valid for (hours, max 720)</span>
              <TextInput
                type="number"
                min={1}
                max={720}
                value={delegateHours}
                onChange={(event) => setDelegateHours(event.target.value)}
              />
            </label>
            <ErrorText message={dialogError} />
          </>
        ) : null}
        {dialog?.kind === "history" ? (
          <>
            {history.isLoading && <LoadingText />}
            {history.isError && <ErrorText message={errorMessage(history.error)} />}
            {history.data && (
              <div className="space-y-3">
                <div className="text-sm">
                  <span className="font-mono text-xs text-teal">{history.data.documentNo}</span> - {history.data.title}{" "}
                  <Badge>{history.data.status}</Badge>
                </div>
                <div className="text-xs text-muted">
                  Requested by {history.data.requestedByEmail} · Created {formatDateTime(history.data.createdAt)}
                </div>
                <pre className="max-h-40 overflow-auto rounded-md border border-line bg-paper p-2 font-mono text-[11px]">
                  {formatJson(history.data.payload)}
                </pre>
                <div className="space-y-2">
                  {history.data.tasks.map((item) => (
                    <div key={item.id} className="rounded-md border border-line bg-paper p-3 text-xs">
                      <div className="flex items-center justify-between gap-2">
                        <span className="font-medium">
                          {item.order}. {item.stepName}
                        </span>
                        <Badge tone={item.status === "approved" ? "good" : item.status === "rejected" ? "bad" : item.status === "open" ? "neutral" : "warn"}>
                          {item.status}
                        </Badge>
                      </div>
                      <div className="mt-1 text-muted">
                        Due {formatDateTime(item.dueAt)}
                        {item.actedAt ? ` · Acted ${formatDateTime(item.actedAt)}${item.actedByEmail ? ` by ${item.actedByEmail}` : ""}` : ""}
                      </div>
                      {item.reason && <div className="mt-1">Reason: {item.reason}</div>}
                    </div>
                  ))}
                </div>
              </div>
            )}
          </>
        ) : null}
      </Modal>
    </div>
  );
}
