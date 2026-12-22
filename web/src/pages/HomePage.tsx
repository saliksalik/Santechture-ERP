import { useQuery } from "@tanstack/react-query";
import {
  ArrowUpRight,
  CheckCircle2,
  ChevronRight,
  GitBranch,
  Inbox,
  KeyRound,
  MonitorSmartphone,
  Plus,
  RefreshCw,
  ScrollText,
  Server,
  ShieldCheck,
  TrendingUp,
  Users,
} from "lucide-react";
import { useMemo } from "react";
import { Link } from "react-router";

import { AreaChart } from "../components/dashboard/AreaChart";
import { DonutChart } from "../components/dashboard/DonutChart";
import { KpiCard, type Kpi } from "../components/dashboard/KpiCard";
import { Badge, Card, ErrorText, LoadingText } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type AuditEventPage,
  type AuditEventResponse,
  type AuditStatsResponse,
  type RoleResponse,
  type SessionResponse,
  type UserResponse,
  type WorkflowDefinitionResponse,
  type WorkflowTaskResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import {
  buildDonut,
  colorForModule,
  formatDayLabel,
  formatModuleLabel,
  moduleOf,
  palette,
  type ChartPoint,
} from "../lib/dashboard";
import { formatDateTime } from "../lib/format";

async function fetchReadiness() {
  const response = await fetch("/health/ready");
  return response.ok ? (await response.text()) || "Healthy" : "Unavailable";
}

const quickLinks = [
  { to: "/approvals", label: "Approvals Inbox", hint: "Submit requests and act on approval tasks", icon: Inbox, permission: "workflow.task.read" },
  { to: "/workflow", label: "Workflow Definitions", hint: "Versioned approval flows and SLA rules", icon: GitBranch, permission: "workflow.definition.manage" },
  { to: "/admin/users", label: "Users", hint: "Create users and assign roles", icon: Users, permission: "iam.user.manage" },
  { to: "/admin/roles", label: "Roles & Permissions", hint: "Role catalogue and permission matrix", icon: ShieldCheck, permission: "iam.role.manage" },
  { to: "/admin/sessions", label: "Sessions Monitor", hint: "Active sessions and force logout", icon: MonitorSmartphone, permission: "iam.session.read" },
  { to: "/audit", label: "Audit Explorer", hint: "Hash-chained audit trail and verification", icon: ScrollText, permission: "audit.read" },
];

export function HomePage() {
  const { user, hasPermission, mfaEnrollmentRequired, mustChangePassword } = useAuth();
  const canReadApprovals = hasPermission("workflow.task.read");
  const canManageWorkflows = hasPermission("workflow.definition.manage");
  const canReadSessions = hasPermission("iam.session.read");
  const canReadAudit = hasPermission("audit.read");
  const canManageUsers = hasPermission("iam.user.manage");
  const canManageRoles = hasPermission("iam.role.manage");

  const readiness = useQuery({ queryKey: ["health", "ready"], queryFn: fetchReadiness, refetchInterval: 15_000 });

  const approvals = useQuery({
    queryKey: ["approvals", "me"],
    enabled: canReadApprovals,
    queryFn: () => unwrap<WorkflowTaskResponse[]>(api.GET("/api/v1/approvals", { params: { query: { assignee: "me" } } })),
    refetchInterval: 30_000,
  });
  const definitions = useQuery({
    queryKey: ["workflow-definitions"],
    enabled: canManageWorkflows,
    queryFn: () => unwrap<WorkflowDefinitionResponse[]>(api.GET("/api/v1/workflow-definitions")),
    refetchInterval: 30_000,
  });
  const sessions = useQuery({
    queryKey: ["sessions"],
    enabled: canReadSessions,
    queryFn: () => unwrap<SessionResponse[]>(api.GET("/api/v1/sessions")),
    refetchInterval: 30_000,
  });
  const auditStats = useQuery({
    queryKey: ["audit-stats", 14],
    enabled: canReadAudit,
    queryFn: () => unwrap<AuditStatsResponse>(api.GET("/api/v1/audit/stats", { params: { query: { days: 14 } } })),
    refetchInterval: 30_000,
  });
  const auditRecent = useQuery({
    queryKey: ["audit-events", "dashboard-recent"],
    enabled: canReadAudit,
    queryFn: () =>
      unwrap<AuditEventPage>(api.GET("/api/v1/audit/events", { params: { query: { page: 1, pageSize: 6 } } })),
    refetchInterval: 30_000,
  });
  const users = useQuery({
    queryKey: ["users"],
    enabled: canManageUsers,
    queryFn: () => unwrap<UserResponse[]>(api.GET("/api/v1/users")),
    refetchInterval: 30_000,
  });
  const roles = useQuery({
    queryKey: ["roles"],
    enabled: canManageRoles,
    queryFn: () => unwrap<RoleResponse[]>(api.GET("/api/v1/roles")),
    refetchInterval: 30_000,
  });

  const windowTotal = Number(auditStats.data?.windowTotal ?? 0);
  const chartPoints = useMemo<ChartPoint[]>(
    () => (auditStats.data?.daily ?? []).map((day) => ({ label: formatDayLabel(day.date), count: Number(day.count) })),
    [auditStats.data],
  );
  const donutSegments = useMemo(() => buildDonut(auditStats.data?.byModule ?? []), [auditStats.data]);
  const recentEvents: AuditEventResponse[] = auditRecent.data?.items ?? [];

  const kpis = useMemo<Kpi[]>(() => {
    const items: Kpi[] = [];
    if (canReadApprovals) {
      const tasks = approvals.data ?? [];
      const overdue = tasks.filter((task) => task.isOverdue).length;
      const failed = approvals.isError;
      items.push({
        label: "Open approvals",
        description: "Workflow tasks waiting in your Approvals Inbox or matching your approver permission.",
        value: failed || approvals.isLoading ? "—" : String(tasks.length),
        hint: failed
          ? "Could not load approvals"
          : approvals.isLoading
            ? "Loading from Approvals API…"
            : overdue > 0
              ? `${overdue} overdue · needs attention`
              : tasks.length === 0
                ? "Inbox is clear"
                : "Awaiting your decision",
        hintTone: failed || overdue > 0 ? "warn" : "success",
        icon: Inbox,
        to: "/approvals",
      });
    }
    if (canManageWorkflows) {
      const list = definitions.data ?? [];
      const active = list.filter((item) => item.isActive).length;
      const failed = definitions.isError;
      items.push({
        label: "Active workflows",
        description: "Workflow definitions that are currently active. Publishing the same name again creates a new version.",
        value: failed || definitions.isLoading ? "—" : String(active),
        hint: failed
          ? "Could not load workflows"
          : definitions.isLoading
            ? "Loading from Workflow API…"
            : `${list.length} version${list.length === 1 ? "" : "s"} published`,
        hintTone: failed ? "warn" : "muted",
        icon: GitBranch,
        to: "/workflow",
      });
    }
    if (canReadSessions) {
      const failed = sessions.isError;
      items.push({
        label: "Active sessions",
        description: "User sessions that are currently valid across all accounts.",
        value: failed || sessions.isLoading ? "—" : String(sessions.data?.length ?? 0),
        hint: failed ? "Could not load sessions" : sessions.isLoading ? "Loading from Sessions API…" : "Signed-in devices",
        hintTone: failed ? "warn" : "muted",
        icon: MonitorSmartphone,
        to: "/admin/sessions",
      });
    }
    if (canReadAudit) {
      const failed = auditStats.isError;
      items.push({
        label: "Audit events",
        description: "Total events stored in the append-only, hash-chained audit log.",
        value: failed || auditStats.isLoading ? "—" : Number(auditStats.data?.totalEvents ?? 0).toLocaleString(),
        hint: failed
          ? "Could not load audit stats"
          : auditStats.isLoading
            ? "Loading from Audit API…"
            : `${windowTotal.toLocaleString()} in the last 14 days`,
        hintTone: failed ? "warn" : "muted",
        icon: ScrollText,
        to: "/audit",
      });
    }
    if (canManageUsers) {
      const list = users.data ?? [];
      const active = list.filter((item) => item.isActive).length;
      const roleCount = roles.data?.length;
      const failed = users.isError;
      items.push({
        label: "Users",
        description: "User accounts in the directory with how many are active and how many roles exist.",
        value: failed || users.isLoading ? "—" : String(list.length),
        hint: failed
          ? "Could not load users"
          : users.isLoading
            ? "Loading from Users API…"
            : roleCount === undefined
              ? `${active} active`
              : `${active} active · ${roleCount} role${roleCount === 1 ? "" : "s"}`,
        hintTone: failed ? "warn" : "muted",
        icon: Users,
        to: "/admin/users",
      });
    } else if (canManageRoles) {
      const failed = roles.isError;
      items.push({
        label: "Roles",
        description: "Roles configured in the permission catalogue.",
        value: failed || roles.isLoading ? "—" : String(roles.data?.length ?? 0),
        hint: failed ? "Could not load roles" : "Role catalogue",
        hintTone: failed ? "warn" : "muted",
        icon: ShieldCheck,
        to: "/admin/roles",
      });
    }
    if (items.length < 3) {
      items.push({
        label: "Your permissions",
        description: "Number of permission keys present in your current access token.",
        value: String(user?.permissions.length ?? 0),
        hint: "Granted in your access token",
        icon: KeyRound,
      });
      items.push({
        label: "Security",
        description: "Whether your account currently meets the multi-factor authentication policy.",
        value: mfaEnrollmentRequired ? "Action" : "OK",
        hint: mfaEnrollmentRequired ? "Authenticator setup required" : "MFA policy satisfied",
        hintTone: mfaEnrollmentRequired ? "warn" : "success",
        icon: ShieldCheck,
      });
    }
    return items;
  }, [
    approvals.data,
    approvals.isError,
    approvals.isLoading,
    auditStats.data,
    auditStats.isError,
    auditStats.isLoading,
    canManageRoles,
    canManageUsers,
    canManageWorkflows,
    canReadApprovals,
    canReadAudit,
    canReadSessions,
    definitions.data,
    definitions.isError,
    definitions.isLoading,
    mfaEnrollmentRequired,
    roles.data,
    roles.isError,
    roles.isLoading,
    sessions.data,
    sessions.isError,
    sessions.isLoading,
    user,
    users.data,
    users.isError,
    users.isLoading,
    windowTotal,
  ]);

  const approvalsByStep = useMemo(() => {
    const counts = new Map<string, number>();
    for (const task of approvals.data ?? []) {
      counts.set(task.stepName, (counts.get(task.stepName) ?? 0) + 1);
    }
    return [...counts.entries()]
      .map(([name, count]) => ({ name, count }))
      .sort((left, right) => right.count - left.count)
      .slice(0, 5);
  }, [approvals.data]);
  const maxStepCount = Math.max(1, ...approvalsByStep.map((item) => item.count));

  const visibleLinks = useMemo(() => quickLinks.filter((link) => hasPermission(link.permission)), [hasPermission]);

  const activeQueries = [
    readiness,
    ...(canReadApprovals ? [approvals] : []),
    ...(canManageWorkflows ? [definitions] : []),
    ...(canReadSessions ? [sessions] : []),
    ...(canReadAudit ? [auditStats, auditRecent] : []),
    ...(canManageUsers ? [users] : []),
    ...(canManageRoles ? [roles] : []),
  ];
  const refreshing = activeQueries.some((query) => query.isFetching);
  const lastUpdatedAt = Math.max(...activeQueries.map((query) => query.dataUpdatedAt));

  async function refreshAll() {
    await Promise.all(activeQueries.map((query) => query.refetch()));
  }

  const apiHealthy = readiness.data === "Healthy";

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold tracking-tight text-ink sm:text-[28px]">Executive Overview</h1>
          <h2 className="mt-1 text-sm font-normal text-ink-2">
            Welcome, {user?.name ?? "user"}. Here is what is happening across Santechture ERP today.
          </h2>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <span
            className="inline-flex items-center gap-1.5 rounded-full border border-success/20 bg-success-soft px-2.5 py-1.5 text-[11px] font-semibold text-success"
            title="Every number, chart and list on this page is fetched live from the backend API."
          >
            <span className="relative flex h-1.5 w-1.5">
              <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-success opacity-60 motion-reduce:hidden" />
              <span className="relative inline-flex h-1.5 w-1.5 rounded-full bg-success" />
            </span>
            Live data
          </span>
          {lastUpdatedAt > 0 && (
            <span className="hidden text-[11px] text-muted sm:inline" title="Time of the last successful API response">
              Updated {new Date(lastUpdatedAt).toLocaleTimeString()}
            </span>
          )}
          <button
            type="button"
            onClick={() => void refreshAll()}
            disabled={refreshing}
            title="Refetch all dashboard data from the backend"
            className="inline-flex items-center gap-1.5 rounded-lg border border-line bg-card px-3 py-1.5 text-xs font-medium text-ink-2 transition hover:border-teal/40 hover:bg-teal-soft/40 hover:text-teal disabled:opacity-60"
          >
            <RefreshCw size={13} aria-hidden="true" className={refreshing ? "animate-spin" : ""} />
            {refreshing ? "Refreshing…" : "Refresh"}
          </button>
          {canReadApprovals && (
            <Link
              to="/approvals"
              className="inline-flex items-center gap-1.5 rounded-lg bg-teal px-4 py-2.5 text-sm font-medium text-white shadow-sm shadow-teal/25 transition hover:brightness-95"
            >
              <Plus size={16} aria-hidden="true" />
              New request
            </Link>
          )}
        </div>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5">
        {kpis.map((item) => (
          <KpiCard key={item.label} item={item} />
        ))}
      </div>

      <div className="grid gap-5 xl:grid-cols-3">
        <div className="space-y-5 xl:col-span-2">
          {canReadAudit ? (
            <>
              <Card>
                <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
                  <div>
                    <h2 className="text-base font-semibold text-ink">Audit activity</h2>
                    <p className="mt-0.5 text-xs text-muted">Audit log events per day · last 14 days (UTC)</p>
                  </div>
                  <div className="text-right">
                    <div className="flex items-center justify-end gap-1.5 text-xl font-bold leading-none text-ink">
                      <TrendingUp size={17} className="text-success" aria-hidden="true" />
                      {windowTotal.toLocaleString()}
                    </div>
                    <div className="mt-1 text-[11px] text-muted">events in last 14 days</div>
                  </div>
                </div>
                {auditStats.isLoading && <LoadingText />}
                {auditStats.isError && <ErrorText message={errorMessage(auditStats.error)} />}
                {auditStats.data && windowTotal === 0 && (
                  <p className="py-10 text-center text-sm text-muted">No audit events recorded in the last 14 days.</p>
                )}
                {auditStats.data && windowTotal > 0 && <AreaChart points={chartPoints} />}
              </Card>

              <Card>
                <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                  <div>
                    <h2 className="text-base font-semibold text-ink">Recent audit events</h2>
                    <p className="mt-0.5 text-xs text-muted">Latest 6 writes from the append-only audit log</p>
                  </div>
                  <Link to="/audit" className="inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2">
                    View all
                    <ArrowUpRight size={13} aria-hidden="true" />
                  </Link>
                </div>
                {auditRecent.isLoading && <LoadingText />}
                {auditRecent.isError && <ErrorText message={errorMessage(auditRecent.error)} />}
                {auditRecent.data && recentEvents.length === 0 && <p className="text-sm text-muted">No audit events recorded yet.</p>}
                {recentEvents.length > 0 && (
                  <div className="overflow-x-auto">
                    <table className="w-full min-w-[560px] text-left text-xs">
                      <thead className="text-[11px] uppercase tracking-wide text-muted">
                        <tr>
                          <th className="rounded-l-lg py-2 pl-3 pr-3 font-semibold">Event</th>
                          <th className="py-2 pr-3 font-semibold">Module</th>
                          <th className="py-2 pr-3 font-semibold">Actor</th>
                          <th className="rounded-r-lg py-2 pr-3 font-semibold">When</th>
                        </tr>
                      </thead>
                      <tbody>
                        {recentEvents.map((event) => {
                          const module = moduleOf(event.action);
                          const color = colorForModule(module);
                          return (
                            <tr key={event.id} className="border-t border-line/70">
                              <td className="py-2.5 pl-3 pr-3">
                                <div className="font-mono text-[11px] font-medium text-ink">{event.action}</div>
                                <div className="mt-0.5 max-w-[180px] truncate text-[10px] text-muted">
                                  {event.entityType} · {event.entityId}
                                </div>
                              </td>
                              <td className="py-2.5 pr-3">
                                <span
                                  className="inline-flex rounded-md px-2 py-0.5 text-[11px] font-semibold capitalize"
                                  style={{ color, backgroundColor: `${color}1f` }}
                                >
                                  {formatModuleLabel(module)}
                                </span>
                              </td>
                              <td className="py-2.5 pr-3 text-ink-2">{event.actorRole ?? "system"}</td>
                              <td className="whitespace-nowrap py-2.5 pr-3 text-muted">{formatDateTime(event.occurredAt)}</td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                )}
              </Card>
            </>
          ) : (
            <Card>
              <h2 className="text-base font-semibold text-ink">Jump back in</h2>
              <p className="mt-0.5 text-xs text-muted">Modules available for your role</p>
              <div className="mt-4 space-y-2">
                {visibleLinks.length === 0 && <p className="text-sm text-muted">No additional modules are enabled for your role.</p>}
                {visibleLinks.map((link) => {
                  const Icon = link.icon;
                  return (
                    <Link
                      key={link.to}
                      to={link.to}
                      className="flex items-center gap-3 rounded-xl border border-line bg-paper/60 p-3 transition hover:border-teal/40 hover:bg-teal-soft/50"
                    >
                      <span className="grid h-10 w-10 shrink-0 place-items-center rounded-full bg-teal-soft text-teal">
                        <Icon size={18} aria-hidden="true" />
                      </span>
                      <div className="min-w-0 flex-1">
                        <div className="text-sm font-semibold text-ink">{link.label}</div>
                        <div className="truncate text-xs text-muted">{link.hint}</div>
                      </div>
                      <ChevronRight size={16} className="text-muted" aria-hidden="true" />
                    </Link>
                  );
                })}
              </div>
            </Card>
          )}
        </div>

        <div className="space-y-5">
          {canReadApprovals && (
            <Card>
              <div className="mb-4 flex items-start justify-between gap-2">
                <div>
                  <h2 className="text-base font-semibold text-ink">Pending approvals</h2>
                  <p className="mt-0.5 text-xs text-muted">Open tasks in your inbox by workflow stage</p>
                </div>
                <Link
                  to="/approvals"
                  aria-label="Open approvals inbox"
                  className="grid h-8 w-8 place-items-center rounded-lg text-muted transition hover:bg-teal-soft hover:text-teal"
                >
                  <ArrowUpRight size={16} aria-hidden="true" />
                </Link>
              </div>
              {approvals.isLoading && <LoadingText />}
              {approvals.isError && <ErrorText message={errorMessage(approvals.error)} />}
              {approvals.data && approvalsByStep.length === 0 && <p className="text-sm text-muted">No open tasks. Your inbox is clear.</p>}
              <div className="space-y-4">
                {approvalsByStep.map((item, index) => (
                  <div key={item.name}>
                    <div className="mb-1.5 flex items-center justify-between gap-2 text-sm">
                      <span className="truncate font-medium text-ink">{item.name}</span>
                      <span className="shrink-0 text-xs text-muted">
                        {item.count} task{item.count === 1 ? "" : "s"}
                      </span>
                    </div>
                    <div className="h-2 overflow-hidden rounded-full bg-paper">
                      <div
                        className="h-full rounded-full"
                        style={{
                          width: `${Math.max(8, (item.count / maxStepCount) * 100)}%`,
                          backgroundColor: palette[index % palette.length],
                        }}
                      />
                    </div>
                  </div>
                ))}
              </div>
            </Card>
          )}

          {canReadAudit && (
            <Card>
              <h2 className="text-base font-semibold text-ink">Audit mix</h2>
              <p className="mt-0.5 text-xs text-muted">Share of audit events by module · last 14 days</p>
              {auditStats.isLoading && <LoadingText />}
              {auditStats.isError && <ErrorText message={errorMessage(auditStats.error)} />}
              {auditStats.data && donutSegments.length === 0 && <p className="mt-3 text-sm text-muted">No events in this period.</p>}
              {donutSegments.length > 0 && (
                <div className="mt-4 space-y-5">
                  <DonutChart segments={donutSegments} total={windowTotal} />
                  <ul className="space-y-2">
                    {donutSegments.map((segment) => (
                      <li key={segment.name} className="flex items-center gap-2 text-xs">
                        <span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ backgroundColor: segment.color }} />
                        <span className="flex-1 truncate capitalize text-ink-2">{formatModuleLabel(segment.name)}</span>
                        <span className="font-semibold text-ink">{segment.count.toLocaleString()}</span>
                        <span className="w-9 text-right text-muted">{Math.round(segment.share * 100)}%</span>
                      </li>
                    ))}
                  </ul>
                </div>
              )}
            </Card>
          )}

          <Card>
            <h2 className="text-base font-semibold text-ink">System overview</h2>
            <p className="mt-0.5 text-xs text-muted">Platform health and your security posture</p>
            <ul className="mt-4 space-y-3.5">
              <li className="flex items-center gap-3">
                <span className="grid h-9 w-9 shrink-0 place-items-center rounded-xl bg-teal-soft text-teal">
                  <Server size={16} aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <div className="text-sm font-medium text-ink">API readiness</div>
                  <div className="truncate text-[11px] text-muted">Backend health check · /health/ready</div>
                </div>
                <Badge tone={apiHealthy ? "good" : readiness.isError || readiness.data ? "bad" : "neutral"}>
                  {apiHealthy ? "Healthy" : readiness.isError || readiness.data ? "Unavailable" : "Checking"}
                </Badge>
              </li>
              <li className="flex items-center gap-3">
                <span className="grid h-9 w-9 shrink-0 place-items-center rounded-xl bg-teal-soft text-teal">
                  <ShieldCheck size={16} aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <div className="text-sm font-medium text-ink">Multi-factor authentication</div>
                  <div className="truncate text-[11px] text-muted">
                    {mfaEnrollmentRequired ? "Setup required for your role" : "Policy satisfied"}
                  </div>
                </div>
                <Badge tone={mfaEnrollmentRequired ? "warn" : "good"}>{mfaEnrollmentRequired ? "Setup" : "Active"}</Badge>
              </li>
              <li className="flex items-center gap-3">
                <span className="grid h-9 w-9 shrink-0 place-items-center rounded-xl bg-teal-soft text-teal">
                  <KeyRound size={16} aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <div className="text-sm font-medium text-ink">Password</div>
                  <div className="truncate text-[11px] text-muted">
                    {mustChangePassword ? "Change required before continuing" : "Up to date"}
                  </div>
                </div>
                <Badge tone={mustChangePassword ? "warn" : "good"}>{mustChangePassword ? "Change" : "OK"}</Badge>
              </li>
              <li className="flex items-start gap-3">
                <span className="grid h-9 w-9 shrink-0 place-items-center rounded-xl bg-teal-soft text-teal">
                  <CheckCircle2 size={16} aria-hidden="true" />
                </span>
                <div className="min-w-0 flex-1">
                  <div className="text-sm font-medium text-ink">Assigned roles</div>
                  <div className="mt-1 flex flex-wrap gap-1.5">
                    {user?.roles.length ? (
                      user.roles.map((role) => (
                        <Badge key={role} tone="good">
                          {role}
                        </Badge>
                      ))
                    ) : (
                      <span className="text-[11px] text-muted">No roles assigned</span>
                    )}
                  </div>
                </div>
              </li>
            </ul>
            <a
              href="/scalar"
              target="_blank"
              rel="noreferrer"
              className="mt-5 inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2"
            >
              Open API reference
              <ArrowUpRight size={13} aria-hidden="true" />
            </a>
          </Card>
        </div>
      </div>

      <p className="text-[11px] text-muted">
        All figures, charts and lists on this page are loaded live from the ERP backend API. Audit charts cover the last 14 days (UTC); hover a point or slice for its exact value.
      </p>
    </div>
  );
}
