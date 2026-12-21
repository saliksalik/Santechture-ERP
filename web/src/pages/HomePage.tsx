import { useQuery } from "@tanstack/react-query";
import {
  ArrowUpRight,
  CheckCircle2,
  ChevronRight,
  CircleAlert,
  GitBranch,
  Inbox,
  KeyRound,
  MonitorSmartphone,
  Plus,
  ScrollText,
  Server,
  ShieldCheck,
  TrendingUp,
  Users,
  type LucideIcon,
} from "lucide-react";
import { useMemo } from "react";
import { Link } from "react-router";

import { Badge, Card, ErrorText, LoadingText } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type AuditEventPage,
  type AuditEventResponse,
  type RoleResponse,
  type SessionResponse,
  type UserResponse,
  type WorkflowDefinitionResponse,
  type WorkflowTaskResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";

async function fetchReadiness() {
  const response = await fetch("/health/ready");
  return response.ok ? (await response.text()) || "Healthy" : "Unavailable";
}

const palette = ["#1a66d6", "#22c55e", "#f59e0b", "#8b5cf6", "#ec4899", "#14b8a6", "#f97316", "#64748b"];

const knownModuleColors: Record<string, string> = {
  auth: "#1a66d6",
  user: "#8b5cf6",
  role: "#0ea5e9",
  session: "#14b8a6",
  workflow: "#22c55e",
  approval: "#22c55e",
  audit: "#f59e0b",
  document: "#ec4899",
};

function moduleOf(action: string) {
  return (action.split(".")[0] || "other").toLowerCase();
}

function colorForModule(module: string, fallbackIndex = 0) {
  return knownModuleColors[module] ?? palette[fallbackIndex % palette.length];
}

type DayBucket = { label: string; count: number };

function buildDailyBuckets(events: AuditEventResponse[], days = 14): DayBucket[] {
  const today = new Date();
  today.setHours(0, 0, 0, 0);
  const counts = new Map<string, number>();
  for (const event of events) {
    const date = new Date(event.occurredAt);
    if (Number.isNaN(date.getTime())) {
      continue;
    }
    date.setHours(0, 0, 0, 0);
    const key = date.toDateString();
    counts.set(key, (counts.get(key) ?? 0) + 1);
  }
  const buckets: DayBucket[] = [];
  for (let offset = days - 1; offset >= 0; offset -= 1) {
    const day = new Date(today);
    day.setDate(today.getDate() - offset);
    buckets.push({
      label: day.toLocaleDateString(undefined, { month: "short", day: "numeric" }),
      count: counts.get(day.toDateString()) ?? 0,
    });
  }
  return buckets;
}

function AreaChart({ buckets }: { buckets: DayBucket[] }) {
  const width = 660;
  const height = 230;
  const pad = { top: 16, right: 14, bottom: 28, left: 34 };
  const innerWidth = width - pad.left - pad.right;
  const innerHeight = height - pad.top - pad.bottom;
  const maxValue = Math.max(4, ...buckets.map((bucket) => bucket.count));
  const stepX = buckets.length > 1 ? innerWidth / (buckets.length - 1) : 0;
  const baseY = pad.top + innerHeight;
  const points = buckets.map((bucket, index) => ({
    ...bucket,
    x: pad.left + index * stepX,
    y: pad.top + innerHeight - (bucket.count / maxValue) * innerHeight,
  }));
  const linePath = points
    .map((point, index) => {
      if (index === 0) {
        return `M ${point.x.toFixed(1)} ${point.y.toFixed(1)}`;
      }
      const previous = points[index - 1];
      const midX = ((previous.x + point.x) / 2).toFixed(1);
      return `C ${midX} ${previous.y.toFixed(1)}, ${midX} ${point.y.toFixed(1)}, ${point.x.toFixed(1)} ${point.y.toFixed(1)}`;
    })
    .join(" ");
  const lastPoint = points[points.length - 1];
  const firstPoint = points[0];
  const areaPath = `${linePath} L ${lastPoint.x.toFixed(1)} ${baseY} L ${firstPoint.x.toFixed(1)} ${baseY} Z`;
  const gridRatios = [0, 0.25, 0.5, 0.75, 1];
  const labelEvery = Math.max(1, Math.ceil(buckets.length / 5));

  return (
    <svg viewBox={`0 0 ${width} ${height}`} className="h-auto w-full" role="img" aria-label="Audit events per day over the last 14 days">
      <defs>
        <linearGradient id="auditAreaFill" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" style={{ stopColor: "var(--color-teal)", stopOpacity: 0.28 }} />
          <stop offset="100%" style={{ stopColor: "var(--color-teal)", stopOpacity: 0.02 }} />
        </linearGradient>
      </defs>
      {gridRatios.map((ratio) => {
        const y = pad.top + innerHeight - ratio * innerHeight;
        return (
          <g key={ratio}>
            <line
              x1={pad.left}
              x2={width - pad.right}
              y1={y}
              y2={y}
              strokeDasharray={ratio === 0 ? undefined : "3 5"}
              style={{ stroke: "var(--color-line)" }}
            />
            <text x={pad.left - 8} y={y + 3} textAnchor="end" fontSize="10" style={{ fill: "var(--color-muted)" }}>
              {Math.round(maxValue * ratio)}
            </text>
          </g>
        );
      })}
      <path d={areaPath} fill="url(#auditAreaFill)" />
      <path d={linePath} fill="none" style={{ stroke: "var(--color-teal)" }} strokeWidth="2.5" strokeLinecap="round" />
      {points.map((point, index) => (
        <g key={`${point.label}-${index}`}>
          {point.count > 0 && (
            <circle cx={point.x} cy={point.y} r="3" style={{ fill: "var(--color-card)", stroke: "var(--color-teal)" }} strokeWidth="2" />
          )}
          {(index % labelEvery === 0 || index === points.length - 1) && (
            <text x={point.x} y={height - 8} textAnchor="middle" fontSize="10" style={{ fill: "var(--color-muted)" }}>
              {point.label}
            </text>
          )}
        </g>
      ))}
    </svg>
  );
}

type DonutSegment = { name: string; count: number; share: number; color: string };

function buildDonut(events: AuditEventResponse[]): DonutSegment[] {
  const counts = new Map<string, number>();
  for (const event of events) {
    const module = moduleOf(event.action);
    counts.set(module, (counts.get(module) ?? 0) + 1);
  }
  const total = events.length;
  const usedColors = new Set<string>();
  return [...counts.entries()]
    .sort((left, right) => right[1] - left[1])
    .map(([name, count], index) => {
      let color = knownModuleColors[name];
      if (!color || usedColors.has(color)) {
        color = palette.find((candidate) => !usedColors.has(candidate)) ?? palette[index % palette.length];
      }
      usedColors.add(color);
      return {
        name,
        count,
        share: total > 0 ? count / total : 0,
        color,
      };
    });
}

function DonutChart({ segments }: { segments: DonutSegment[] }) {
  const size = 168;
  const strokeWidth = 22;
  const radius = (size - strokeWidth) / 2;
  const circumference = 2 * Math.PI * radius;
  const total = segments.reduce((sum, segment) => sum + segment.count, 0);
  let offset = 0;
  const drawn = segments.map((segment) => {
    const length = segment.share * circumference;
    const item = { ...segment, length, offset };
    offset += length;
    return item;
  });

  return (
    <div className="relative mx-auto h-[168px] w-[168px]">
      <svg viewBox={`0 0 ${size} ${size}`} className="h-full w-full -rotate-90" role="img" aria-label="Audit events by module">
        <circle
          cx={size / 2}
          cy={size / 2}
          r={radius}
          fill="none"
          strokeWidth={strokeWidth}
          style={{ stroke: "var(--color-line)" }}
          opacity={0.65}
        />
        {drawn.map((segment) => (
          <circle
            key={segment.name}
            cx={size / 2}
            cy={size / 2}
            r={radius}
            fill="none"
            stroke={segment.color}
            strokeWidth={strokeWidth}
            strokeDasharray={`${Math.max(segment.length - 1.5, 0.5)} ${circumference}`}
            strokeDashoffset={-segment.offset}
          />
        ))}
      </svg>
      <div className="absolute inset-0 flex flex-col items-center justify-center">
        <span className="text-2xl font-bold leading-none tracking-tight text-ink">{total}</span>
        <span className="mt-1 text-[10px] font-semibold uppercase tracking-[0.12em] text-muted">Events</span>
      </div>
    </div>
  );
}

type Kpi = {
  label: string;
  value: string;
  hint: string;
  hintTone?: "muted" | "success" | "warn";
  icon: LucideIcon;
  to?: string;
};

const hintToneClass: Record<NonNullable<Kpi["hintTone"]>, string> = {
  muted: "text-muted",
  success: "text-success",
  warn: "text-warn",
};

function KpiCard({ item }: { item: Kpi }) {
  const Icon = item.icon;
  const tone = item.hintTone ?? "muted";
  const body = (
    <>
      <div className="flex items-center gap-3">
        <span className="grid h-11 w-11 shrink-0 place-items-center rounded-full bg-teal-soft text-teal">
          <Icon size={20} aria-hidden="true" />
        </span>
        <div className="min-w-0">
          <div className="truncate text-xs font-medium text-muted">{item.label}</div>
          <div className="mt-1 text-2xl font-bold leading-none tracking-tight text-ink">{item.value}</div>
        </div>
      </div>
      <div className={`mt-3.5 flex items-center gap-1.5 text-[11px] font-medium ${hintToneClass[tone]}`}>
        {tone === "success" && <TrendingUp size={13} aria-hidden="true" />}
        {tone === "warn" && <CircleAlert size={13} aria-hidden="true" />}
        <span className="truncate">{item.hint}</span>
      </div>
    </>
  );
  const baseClass =
    "block rounded-2xl border border-line bg-card p-4 shadow-[0_1px_2px_rgba(16,24,40,0.04),0_10px_28px_-22px_rgba(16,24,40,0.25)] transition";
  if (!item.to) {
    return <div className={baseClass}>{body}</div>;
  }
  return (
    <Link
      to={item.to}
      className={`${baseClass} hover:-translate-y-0.5 hover:border-teal/40 hover:shadow-[0_14px_30px_-18px_rgba(26,115,232,0.45)]`}
    >
      {body}
    </Link>
  );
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
  });
  const definitions = useQuery({
    queryKey: ["workflow-definitions"],
    enabled: canManageWorkflows,
    queryFn: () => unwrap<WorkflowDefinitionResponse[]>(api.GET("/api/v1/workflow-definitions")),
  });
  const sessions = useQuery({
    queryKey: ["sessions"],
    enabled: canReadSessions,
    queryFn: () => unwrap<SessionResponse[]>(api.GET("/api/v1/sessions")),
    refetchInterval: 30_000,
  });
  const audit = useQuery({
    queryKey: ["audit-events", "dashboard"],
    enabled: canReadAudit,
    queryFn: () =>
      unwrap<AuditEventPage>(api.GET("/api/v1/audit/events", { params: { query: { page: 1, pageSize: 200 } } })),
  });
  const users = useQuery({
    queryKey: ["users"],
    enabled: canManageUsers,
    queryFn: () => unwrap<UserResponse[]>(api.GET("/api/v1/users")),
  });
  const roles = useQuery({
    queryKey: ["roles"],
    enabled: canManageRoles,
    queryFn: () => unwrap<RoleResponse[]>(api.GET("/api/v1/roles")),
  });

  const kpis = useMemo<Kpi[]>(() => {
    const items: Kpi[] = [];
    if (canReadApprovals) {
      const tasks = approvals.data ?? [];
      const overdue = tasks.filter((task) => task.isOverdue).length;
      items.push({
        label: "Open approvals",
        value: approvals.isLoading ? "—" : String(tasks.length),
        hint: overdue > 0 ? `${overdue} overdue` : tasks.length === 0 ? (approvals.isLoading ? "Loading inbox" : "Inbox is clear") : "Awaiting your decision",
        hintTone: overdue > 0 ? "warn" : "success",
        icon: Inbox,
        to: "/approvals",
      });
    }
    if (canManageWorkflows) {
      const list = definitions.data ?? [];
      const active = list.filter((item) => item.isActive).length;
      items.push({
        label: "Workflow definitions",
        value: definitions.isLoading ? "—" : String(active),
        hint: `${list.length} version${list.length === 1 ? "" : "s"} published`,
        icon: GitBranch,
        to: "/workflow",
      });
    }
    if (canReadSessions) {
      items.push({
        label: "Active sessions",
        value: sessions.isLoading ? "—" : String(sessions.data?.length ?? 0),
        hint: "Signed-in devices",
        icon: MonitorSmartphone,
        to: "/admin/sessions",
      });
    }
    if (canReadAudit) {
      items.push({
        label: "Audit events",
        value: audit.isLoading ? "—" : Number(audit.data?.total ?? 0).toLocaleString(),
        hint: "Hash-chained trail",
        icon: ScrollText,
        to: "/audit",
      });
    }
    if (canManageUsers) {
      const list = users.data ?? [];
      const active = list.filter((item) => item.isActive).length;
      const roleCount = roles.data?.length;
      items.push({
        label: "Users",
        value: users.isLoading ? "—" : String(list.length),
        hint: roleCount === undefined ? `${active} active` : `${active} active · ${roleCount} role${roleCount === 1 ? "" : "s"}`,
        icon: Users,
        to: "/admin/users",
      });
    } else if (canManageRoles) {
      items.push({
        label: "Roles",
        value: roles.isLoading ? "—" : String(roles.data?.length ?? 0),
        hint: "Role catalogue",
        icon: ShieldCheck,
        to: "/admin/roles",
      });
    }
    if (items.length < 3) {
      items.push({
        label: "Your permissions",
        value: String(user?.permissions.length ?? 0),
        hint: "Granted in your access token",
        icon: KeyRound,
      });
      items.push({
        label: "Security",
        value: mfaEnrollmentRequired ? "Action" : "OK",
        hint: mfaEnrollmentRequired ? "Authenticator setup required" : "MFA policy satisfied",
        hintTone: mfaEnrollmentRequired ? "warn" : "success",
        icon: ShieldCheck,
      });
    }
    return items;
  }, [
    approvals.data,
    approvals.isLoading,
    audit.data,
    audit.isLoading,
    canManageRoles,
    canManageUsers,
    canManageWorkflows,
    canReadApprovals,
    canReadAudit,
    canReadSessions,
    definitions.data,
    definitions.isLoading,
    mfaEnrollmentRequired,
    roles.data,
    roles.isLoading,
    sessions.data,
    sessions.isLoading,
    user,
    users.data,
    users.isLoading,
  ]);

  const auditItems = useMemo(() => audit.data?.items ?? [], [audit.data]);
  const buckets = useMemo(() => buildDailyBuckets(auditItems), [auditItems]);
  const windowTotal = buckets.reduce((sum, bucket) => sum + bucket.count, 0);
  const donutSegments = useMemo(() => buildDonut(auditItems), [auditItems]);
  const recentEvents = auditItems.slice(0, 6);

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
                    <p className="mt-0.5 text-xs text-muted">Events recorded over the last 14 days</p>
                  </div>
                  <div className="text-right">
                    <div className="flex items-center justify-end gap-1.5 text-xl font-bold leading-none text-ink">
                      <TrendingUp size={17} className="text-success" aria-hidden="true" />
                      {windowTotal}
                    </div>
                    <div className="mt-1 text-[11px] text-muted">events in window</div>
                  </div>
                </div>
                {audit.isLoading && <LoadingText />}
                {audit.isError && <ErrorText message={errorMessage(audit.error)} />}
                {audit.data && <AreaChart buckets={buckets} />}
              </Card>

              <Card>
                <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                  <div>
                    <h2 className="text-base font-semibold text-ink">Recent audit events</h2>
                    <p className="mt-0.5 text-xs text-muted">Every write is hash-chained and append-only</p>
                  </div>
                  <Link to="/audit" className="inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2">
                    View all
                    <ArrowUpRight size={13} aria-hidden="true" />
                  </Link>
                </div>
                {audit.isLoading && <LoadingText />}
                {audit.isError && <ErrorText message={errorMessage(audit.error)} />}
                {audit.data && recentEvents.length === 0 && <p className="text-sm text-muted">No audit events yet.</p>}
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
                                  {module.replace(/_/g, " ")}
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
                  <p className="mt-0.5 text-xs text-muted">Open tasks by workflow stage</p>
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
              {approvals.data && approvalsByStep.length === 0 && (
                <p className="text-sm text-muted">No open tasks. Your inbox is clear.</p>
              )}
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
              <p className="mt-0.5 text-xs text-muted">Events by module · latest {auditItems.length}</p>
              {audit.isLoading && <LoadingText />}
              {audit.isError && <ErrorText message={errorMessage(audit.error)} />}
              {audit.data && donutSegments.length === 0 && <p className="mt-3 text-sm text-muted">No events to summarise yet.</p>}
              {donutSegments.length > 0 && (
                <div className="mt-4 space-y-5">
                  <DonutChart segments={donutSegments} />
                  <ul className="space-y-2">
                    {donutSegments.slice(0, 6).map((segment) => (
                      <li key={segment.name} className="flex items-center gap-2 text-xs">
                        <span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ backgroundColor: segment.color }} />
                        <span className="flex-1 truncate capitalize text-ink-2">{segment.name.replace(/_/g, " ")}</span>
                        <span className="font-semibold text-ink">{segment.count}</span>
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
                  <div className="truncate font-mono text-[11px] text-muted">{readiness.data ?? "Checking…"}</div>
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
    </div>
  );
}
