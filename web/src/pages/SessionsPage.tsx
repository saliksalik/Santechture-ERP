import { useQuery, useQueryClient } from "@tanstack/react-query";
import { LogOut, MoveLeft } from "lucide-react";
import { useState } from "react";

import { NoAccess, PermissionGate } from "../components/PermissionGate";
import { SwipeActions } from "../components/SwipeActions";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader } from "../components/ui";
import { api, errorMessage, unwrap, type SessionResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";

export function SessionsPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("iam.session.read")) {
    return <NoAccess permission="iam.session.read" />;
  }
  return <SessionsContent />;
}

function SessionsContent() {
  const { hasPermission } = useAuth();
  const canRevoke = hasPermission("iam.session.revoke");
  const queryClient = useQueryClient();
  const [busyId, setBusyId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const sessions = useQuery({
    queryKey: ["sessions"],
    queryFn: () => unwrap<SessionResponse[]>(api.GET("/api/v1/sessions")),
    refetchInterval: 15_000,
  });

  async function revoke(session: SessionResponse) {
    if (busyId) {
      return;
    }
    setBusyId(session.id);
    setError(null);
    const queryKey = ["sessions"] as const;
    const previous = queryClient.getQueryData<SessionResponse[]>(queryKey);
    queryClient.setQueryData<SessionResponse[]>(queryKey, (current) => (current ?? []).filter((item) => item.id !== session.id));
    try {
      await unwrap(api.DELETE("/api/v1/sessions/{id}", { params: { path: { id: session.id } } }));
    } catch (caught) {
      if (previous) {
        queryClient.setQueryData(queryKey, previous);
      }
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
      void queryClient.invalidateQueries({ queryKey: ["sessions"] });
    }
  }

  const hasRevocable = canRevoke && (sessions.data ?? []).some((session) => !session.isCurrent);

  return (
    <div className="space-y-5">
      <PageHeader
        title="Sessions Monitor"
        subtitle="Active sessions across the platform; revocation takes effect immediately"
        actions={
          <Button variant="secondary" onClick={() => void sessions.refetch()}>
            Refresh
          </Button>
        }
      />
      <Card>
        <div className="space-y-3">
          <ErrorText message={error} />
          {hasRevocable && (
            <p className="flex items-center gap-1.5 text-[11px] text-muted">
              <MoveLeft size={13} aria-hidden="true" />
              Swipe left on another user&apos;s session to force logout.
            </p>
          )}
          {sessions.isLoading && <LoadingText />}
          {sessions.isError && <ErrorText message={errorMessage(sessions.error)} />}
          {sessions.data?.length === 0 && <p className="text-sm text-muted">No active sessions.</p>}
          <div className="space-y-2">
            {sessions.data?.map((session) => {
              const isPending = busyId === session.id;
              const canRevokeThis = canRevoke && !session.isCurrent;
              return (
                <SwipeActions
                  key={session.id}
                  disabled={isPending}
                  className="border border-line bg-card"
                  contentClassName="bg-paper p-4"
                  actions={
                    canRevokeThis
                      ? [
                          {
                            key: "revoke",
                            label: "Force logout",
                            ariaLabel: `Quick force logout ${session.userEmail}`,
                            icon: <LogOut size={18} aria-hidden="true" />,
                            tone: "reject" as const,
                            onAction: () => void revoke(session),
                            disabled: isPending,
                          },
                        ]
                      : []
                  }
                >
                  <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="min-w-0">
                      <div className="font-medium">{session.userFullName}</div>
                      <div className="text-xs text-muted">{session.userEmail}</div>
                    </div>
                    <div className="flex flex-wrap items-center gap-2">
                      {session.isCurrent ? (
                        <Badge tone="good">This session</Badge>
                      ) : (
                        <PermissionGate permission="iam.session.revoke" fallback={<span className="text-xs text-muted">—</span>}>
                          <Button variant="danger" onClick={() => void revoke(session)} disabled={isPending}>
                            {isPending ? "Revoking…" : "Force logout"}
                          </Button>
                        </PermissionGate>
                      )}
                    </div>
                  </div>
                  <dl className="mt-3 grid gap-x-4 gap-y-2 text-xs sm:grid-cols-2 lg:grid-cols-4">
                    <div className="min-w-0">
                      <dt className="text-muted">Device</dt>
                      <dd className="truncate" title={session.userAgent ?? undefined}>
                        {session.userAgent || "Unknown device"}
                      </dd>
                    </div>
                    <div>
                      <dt className="text-muted">IP address</dt>
                      <dd className="font-mono">{session.ipAddress ?? "—"}</dd>
                    </div>
                    <div>
                      <dt className="text-muted">Created</dt>
                      <dd>{formatDateTime(session.createdAt)}</dd>
                    </div>
                    <div>
                      <dt className="text-muted">Last active</dt>
                      <dd>{formatDateTime(session.lastActiveAt)}</dd>
                    </div>
                    <div>
                      <dt className="text-muted">Expires</dt>
                      <dd>{formatDateTime(session.expiresAt)}</dd>
                    </div>
                  </dl>
                </SwipeActions>
              );
            })}
          </div>
        </div>
      </Card>
    </div>
  );
}
