import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess, PermissionGate } from "../components/PermissionGate";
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
  const queryClient = useQueryClient();
  const [busyId, setBusyId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const sessions = useQuery({
    queryKey: ["sessions"],
    queryFn: () => unwrap<SessionResponse[]>(api.GET("/api/v1/sessions")),
    refetchInterval: 15_000,
  });

  async function revoke(session: SessionResponse) {
    setBusyId(session.id);
    setError(null);
    try {
      await unwrap(api.DELETE("/api/v1/sessions/{id}", { params: { path: { id: session.id } } }));
      void queryClient.invalidateQueries({ queryKey: ["sessions"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusyId(null);
    }
  }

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
          {sessions.isLoading && <LoadingText />}
          {sessions.isError && <ErrorText message={errorMessage(sessions.error)} />}
          {sessions.data?.length === 0 && <p className="text-sm text-muted">No active sessions.</p>}
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-xs text-muted">
                <tr>
                  <th className="py-1.5 pr-3">User</th>
                  <th className="py-1.5 pr-3">Device / IP</th>
                  <th className="py-1.5 pr-3">Created</th>
                  <th className="py-1.5 pr-3">Last active</th>
                  <th className="py-1.5 pr-3">Expires</th>
                  <th className="py-1.5">Action</th>
                </tr>
              </thead>
              <tbody>
                {sessions.data?.map((session) => (
                  <tr key={session.id} className="border-t border-line align-top">
                    <td className="py-2 pr-3">
                      <div className="font-medium">{session.userFullName}</div>
                      <div className="text-xs text-muted">{session.userEmail}</div>
                    </td>
                    <td className="max-w-[260px] py-2 pr-3">
                      <div className="truncate text-xs" title={session.userAgent ?? undefined}>
                        {session.userAgent || "Unknown device"}
                      </div>
                      <div className="font-mono text-[11px] text-muted">{session.ipAddress ?? "—"}</div>
                    </td>
                    <td className="py-2 pr-3 text-xs">{formatDateTime(session.createdAt)}</td>
                    <td className="py-2 pr-3 text-xs">{formatDateTime(session.lastActiveAt)}</td>
                    <td className="py-2 pr-3 text-xs">{formatDateTime(session.expiresAt)}</td>
                    <td className="py-2">
                      {session.isCurrent ? (
                        <Badge tone="good">This session</Badge>
                      ) : (
                        <PermissionGate permission="iam.session.revoke" fallback={<span className="text-xs text-muted">—</span>}>
                          <Button variant="danger" onClick={() => void revoke(session)} disabled={busyId === session.id}>
                            {busyId === session.id ? "Revoking…" : "Force logout"}
                          </Button>
                        </PermissionGate>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </Card>
    </div>
  );
}
