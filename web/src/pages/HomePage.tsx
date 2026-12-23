import { useQuery } from "@tanstack/react-query";
import {
  ArrowUpRight,
  CalendarRange,
  Check,
  CheckCircle2,
  ChevronRight,
  Filter,
  GitBranch,
  GripVertical,
  Inbox,
  KeyRound,
  LayoutGrid,
  MonitorSmartphone,
  Plus,
  RefreshCw,
  ScrollText,
  Server,
  ShieldCheck,
  Users,
  X,
} from "lucide-react";
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Link } from "react-router";

import { AreaChart } from "../components/dashboard/AreaChart";
import { DonutChart } from "../components/dashboard/DonutChart";
import { KpiCard, type Kpi } from "../components/dashboard/KpiCard";
import { Badge, Button, ErrorText, LoadingText } from "../components/ui";
import { ThemeSwatchGrid } from "../components/ThemePalettePicker";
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
import { useColorTheme } from "../lib/theme";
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

type WidgetKey = "activity" | "modules" | "recent" | "approvals" | "mix" | "system";
type PopoverKey = "edit" | "filters" | "timeline" | null;

const widgetOptions: { key: WidgetKey; label: string }[] = [
  { key: "activity", label: "Audit activity" },
  { key: "modules", label: "Audit by module" },
  { key: "recent", label: "Recent audit events" },
  { key: "approvals", label: "Pending approvals" },
  { key: "mix", label: "Audit mix" },
  { key: "system", label: "System overview" },
];

const defaultWidgets: Record<WidgetKey, boolean> = {
  activity: true,
  modules: true,
  recent: true,
  approvals: true,
  mix: true,
  system: true,
};

const dayOptions = [7, 14, 30];
const kpiAccents = ["#4f6bd6", "#7b4a99", "#27a567", "#e0a03a", "#c75b8b"];
const panelClass = "rounded-lg border border-line bg-card shadow-[0_1px_2px_rgba(24,32,74,0.05),0_12px_30px_-24px_rgba(42,54,124,0.38)]";

function DashPanel({
  title,
  subtitle,
  action,
  children,
}: {
  title: string;
  subtitle?: string;
  action?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section className={panelClass}>
      <div className="flex flex-wrap items-start justify-between gap-2 px-5 pb-3 pt-4">
        <div>
          <h2 className="text-[12px] font-bold uppercase tracking-[0.14em] text-ink">{title}</h2>
          {subtitle && <p className="mt-0.5 text-[11px] text-muted">{subtitle}</p>}
        </div>
        {action}
      </div>
      {children}
    </section>
  );
}

export function HomePage() {
  const { user, hasPermission, mfaEnrollmentRequired, mustChangePassword } = useAuth();
  const canReadApprovals = hasPermission("workflow.task.read");
  const canManageWorkflows = hasPermission("workflow.definition.manage");
  const canReadSessions = hasPermission("iam.session.read");
  const canReadAudit = hasPermission("audit.read");
  const canManageUsers = hasPermission("iam.user.manage");
  const canManageRoles = hasPermission("iam.role.manage");

  const [days, setDays] = useState(14);
  const [widgets, setWidgets] = useState<Record<WidgetKey, boolean>>(defaultWidgets);
  const { setTheme } = useColorTheme();
  const [moduleFilter, setModuleFilter] = useState<string[] | null>(null);
  const [filterDraft, setFilterDraft] = useState<string[]>([]);
  const [openPopover, setOpenPopover] = useState<PopoverKey>(null);
  const toolbarRef = useRef<HTMLDivElement>(null);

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
    queryKey: ["audit-stats", days],
    enabled: canReadAudit,
    queryFn: () => unwrap<AuditStatsResponse>(api.GET("/api/v1/audit/stats", { params: { query: { days } } })),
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
  const moduleOptions = useMemo(() => (auditStats.data?.byModule ?? []).map((row) => row.module), [auditStats.data]);
  const filteredModuleRows = useMemo(() => {
    const rows = auditStats.data?.byModule ?? [];
    return moduleFilter ? rows.filter((row) => moduleFilter.includes(row.module)) : rows;
  }, [auditStats.data, moduleFilter]);
  const filteredTotal = useMemo(() => filteredModuleRows.reduce((sum, row) => sum + Number(row.count), 0), [filteredModuleRows]);
  const breakdownRows = useMemo(
    () =>
      filteredModuleRows
        .map((row) => {
          const count = Number(row.count);
          return {
            name: row.module,
            count,
            share: filteredTotal > 0 ? count / filteredTotal : 0,
            color: colorForModule(row.module),
          };
        })
        .sort((left, right) => right.count - left.count),
    [filteredModuleRows, filteredTotal],
  );
  const donutSegments = useMemo(() => buildDonut(filteredModuleRows), [filteredModuleRows]);
  const recentEvents: AuditEventResponse[] = auditRecent.data?.items ?? [];
  const peakDay = useMemo(
    () => chartPoints.reduce<ChartPoint | null>((best, point) => (!best || point.count > best.count ? point : best), null),
    [chartPoints],
  );
  const dailyAverage = chartPoints.length > 0 ? Math.round(windowTotal / chartPoints.length) : 0;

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
        accent: kpiAccents[items.length % kpiAccents.length],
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
        accent: kpiAccents[items.length % kpiAccents.length],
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
        accent: kpiAccents[items.length % kpiAccents.length],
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
            : `${windowTotal.toLocaleString()} in the last ${days} days`,
        hintTone: failed ? "warn" : "muted",
        icon: ScrollText,
        accent: kpiAccents[items.length % kpiAccents.length],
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
        accent: kpiAccents[items.length % kpiAccents.length],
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
        accent: kpiAccents[items.length % kpiAccents.length],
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
        accent: kpiAccents[items.length % kpiAccents.length],
      });
      items.push({
        label: "Security",
        description: "Whether your account currently meets the multi-factor authentication policy.",
        value: mfaEnrollmentRequired ? "Action" : "OK",
        hint: mfaEnrollmentRequired ? "Authenticator setup required" : "MFA policy satisfied",
        hintTone: mfaEnrollmentRequired ? "warn" : "success",
        icon: ShieldCheck,
        accent: kpiAccents[items.length % kpiAccents.length],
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
    days,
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

  useEffect(() => {
    if (!openPopover) {
      return;
    }
    function onPointerDown(event: MouseEvent) {
      if (toolbarRef.current && !toolbarRef.current.contains(event.target as Node)) {
        setOpenPopover(null);
      }
    }
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        setOpenPopover(null);
      }
    }
    document.addEventListener("mousedown", onPointerDown);
    window.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("mousedown", onPointerDown);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, [openPopover]);

  const apiHealthy = readiness.data === "Healthy";

  function togglePopover(next: Exclude<PopoverKey, null>) {
    if (openPopover === next) {
      setOpenPopover(null);
      return;
    }
    if (next === "filters") {
      setFilterDraft(moduleFilter ?? moduleOptions);
    }
    setOpenPopover(next);
  }

  function toggleWidget(key: WidgetKey) {
    setWidgets((current) => ({ ...current, [key]: !current[key] }));
  }

    function resetDashboard() {
    setWidgets(defaultWidgets);
    setTheme("indigo");
  }

  function applyFilters() {
    if (filterDraft.length === 0 || filterDraft.length === moduleOptions.length) {
      setModuleFilter(null);
    } else {
      setModuleFilter(filterDraft);
    }
    setOpenPopover(null);
  }

  function selectDays(next: number) {
    setDays(next);
    setModuleFilter(null);
    setOpenPopover(null);
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <div className="flex items-center gap-2 text-[10px] font-bold uppercase tracking-[0.2em] text-muted">
            <span aria-hidden="true" className="h-px w-5 bg-teal" />
            SERP Workspace
          </div>
          <h1 className="mt-1 text-[22px] font-bold uppercase tracking-[0.08em] text-ink">Home</h1>
          <h2 className="mt-1 text-[13px] font-normal text-ink-2">
            Welcome, {user?.name ?? "user"}. Here is what is happening across SERP today.
          </h2>
        </div>

        <div ref={toolbarRef} className="relative flex flex-wrap items-center justify-end gap-2">
          <Button variant="secondary" size="sm" onClick={() => togglePopover("edit")} aria-expanded={openPopover === "edit"}>
            <LayoutGrid size={14} aria-hidden="true" />
            Edit Dashboard
          </Button>
          <Button variant="secondary" size="sm" onClick={() => togglePopover("filters")} aria-expanded={openPopover === "filters"}>
            <Filter size={14} aria-hidden="true" />
            Filters
          </Button>
          <Button variant="secondary" size="sm" onClick={() => togglePopover("timeline")} aria-expanded={openPopover === "timeline"}>
            <CalendarRange size={14} aria-hidden="true" />
            Timeline
          </Button>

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
            <span className="hidden text-[11px] text-muted xl:inline" title="Time of the last successful API response">
              Updated {new Date(lastUpdatedAt).toLocaleTimeString()}
            </span>
          )}
          <Button
            variant="secondary"
            size="sm"
            onClick={() => void refreshAll()}
            disabled={refreshing}
            title="Refetch all dashboard data from the backend"
          >
            <RefreshCw size={13} aria-hidden="true" className={refreshing ? "animate-spin" : ""} />
            {refreshing ? "Refreshing…" : "Refresh"}
          </Button>
          {canReadApprovals && (
            <Link
              to="/approvals"
              className="inline-flex items-center justify-center gap-1.5 rounded-md bg-teal px-3.5 py-2 text-sm font-medium text-white shadow-[0_8px_18px_-10px_color-mix(in_srgb,var(--color-teal)_80%,transparent)] transition hover:bg-teal-2"
            >
              <Plus size={15} aria-hidden="true" />
              New request
            </Link>
          )}

          {openPopover === "edit" && (
            <div className="dash-pop absolute right-0 top-full z-40 mt-2 w-[292px] rounded-lg border border-line bg-card text-ink shadow-2xl">
              <div className="flex items-center justify-between border-b border-line px-4 py-3">
                <span className="text-[11px] font-bold uppercase tracking-[0.14em] text-ink">Edit Dashboard</span>
                <button
                  type="button"
                  onClick={() => setOpenPopover(null)}
                  aria-label="Close dashboard editor"
                  className="text-muted transition hover:text-ink"
                >
                  <X size={15} aria-hidden="true" />
                </button>
              </div>
              <div className="px-4 py-3">
                <div className="text-[10px] font-bold uppercase tracking-[0.14em] text-muted">Widgets</div>
                <div className="mt-2 space-y-1">
                  {widgetOptions.map((option) => (
                    <label
                      key={option.key}
                      className="flex cursor-pointer items-center gap-2 rounded-md px-1.5 py-1.5 text-[13px] text-ink-2 transition hover:bg-paper"
                    >
                      <GripVertical size={13} aria-hidden="true" className="shrink-0 text-muted" />
                      <input
                        type="checkbox"
                        checked={widgets[option.key]}
                        onChange={() => toggleWidget(option.key)}
                        className="h-3.5 w-3.5 accent-teal"
                      />
                      <span>{option.label}</span>
                    </label>
                  ))}
                </div>
                <div className="mt-4 text-[10px] font-bold uppercase tracking-[0.14em] text-muted">Color theme</div>
                <div className="mt-2">
                  <ThemeSwatchGrid />
                </div>
              </div>
              <div className="flex justify-end gap-2 border-t border-line px-4 py-3">
                <Button variant="secondary" size="sm" onClick={resetDashboard}>
                  Reset
                </Button>
                <Button size="sm" onClick={() => setOpenPopover(null)}>
                  Apply
                </Button>
              </div>
            </div>
          )}

          {openPopover === "filters" && (
            <div className="dash-pop absolute right-0 top-full z-40 mt-2 w-[272px] rounded-lg border border-line bg-card text-ink shadow-2xl">
              <div className="flex items-center justify-between border-b border-line px-4 py-3">
                <span className="text-[11px] font-bold uppercase tracking-[0.14em] text-ink">Filters</span>
                <button
                  type="button"
                  onClick={() => setOpenPopover(null)}
                  aria-label="Close filters"
                  className="text-muted transition hover:text-ink"
                >
                  <X size={15} aria-hidden="true" />
                </button>
              </div>
              <div className="px-4 py-3">
                <div className="text-[10px] font-bold uppercase tracking-[0.14em] text-muted">Audit modules</div>
                {moduleOptions.length === 0 ? (
                  <p className="mt-2 text-xs text-muted">No module data is available for this window.</p>
                ) : (
                  <div className="mt-2 max-h-[248px] space-y-1 overflow-y-auto pr-1">
                    {moduleOptions.map((module) => (
                      <label
                        key={module}
                        className="flex cursor-pointer items-center gap-2 rounded-md px-1.5 py-1.5 text-[13px] text-ink-2 transition hover:bg-paper"
                      >
                        <input
                          type="checkbox"
                          checked={filterDraft.includes(module)}
                          onChange={() =>
                            setFilterDraft((current) =>
                              current.includes(module) ? current.filter((item) => item !== module) : [...current, module],
                            )
                          }
                          className="h-3.5 w-3.5 accent-teal"
                        />
                        <span className="h-2.5 w-2.5 shrink-0 rounded-sm" style={{ backgroundColor: colorForModule(module) }} />
                        <span className="truncate capitalize">{formatModuleLabel(module)}</span>
                      </label>
                    ))}
                  </div>
                )}
                <p className="mt-3 text-[11px] leading-relaxed text-muted">
                  Applies to the module breakdown and audit mix charts. Keep all checked to show every module.
                </p>
              </div>
              <div className="flex justify-end gap-2 border-t border-line px-4 py-3">
                <Button variant="secondary" size="sm" onClick={() => setOpenPopover(null)}>
                  Cancel
                </Button>
                <Button size="sm" onClick={applyFilters}>
                  Apply
                </Button>
              </div>
            </div>
          )}

          {openPopover === "timeline" && (
            <div className="dash-pop absolute right-0 top-full z-40 mt-2 w-[252px] rounded-lg border border-line bg-card text-ink shadow-2xl">
              <div className="flex items-center justify-between border-b border-line px-4 py-3">
                <span className="text-[11px] font-bold uppercase tracking-[0.14em] text-ink">Timeline</span>
                <button
                  type="button"
                  onClick={() => setOpenPopover(null)}
                  aria-label="Close timeline"
                  className="text-muted transition hover:text-ink"
                >
                  <X size={15} aria-hidden="true" />
                </button>
              </div>
              <div className="space-y-1 p-2">
                {dayOptions.map((option) => (
                  <button
                    key={option}
                    type="button"
                    onClick={() => selectDays(option)}
                    className={`flex w-full items-center justify-between rounded-md px-3 py-2 text-left text-[13px] transition ${
                      days === option ? "bg-teal-soft font-semibold text-teal" : "text-ink-2 hover:bg-paper"
                    }`}
                  >
                    <span>Last {option} days</span>
                    {days === option && <Check size={14} aria-hidden="true" />}
                  </button>
                ))}
                <p className="rounded-md bg-paper px-3 py-2 text-[11px] leading-relaxed text-muted">
                  Audit charts reload from the Audit API for the selected window.
                </p>
              </div>
            </div>
          )}
        </div>
      </div>

      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5">
        {kpis.map((item) => (
          <KpiCard key={item.label} item={item} />
        ))}
      </div>

      <div className="grid gap-4 xl:grid-cols-12">
        <div className="space-y-4 xl:col-span-8">
          {canReadAudit ? (
            <>
              {widgets.activity && (
                <section className={`overflow-hidden ${panelClass}`}>
                  <div className="flex flex-wrap items-start justify-between gap-3 border-b border-line px-5 py-4">
                    <div>
                      <h2 className="text-[12px] font-bold uppercase tracking-[0.14em] text-ink">Audit activity</h2>
                      <p className="mt-0.5 text-[11px] text-muted">
                        Audit log events per day · last {days} days (UTC)
                      </p>
                    </div>
                    <div className="flex items-center gap-3 text-[11px] font-medium text-muted">
                      <span className="inline-flex items-center gap-1.5">
                        <span aria-hidden="true" className="h-2.5 w-2.5 rounded-sm bg-teal" />
                        Daily events
                      </span>
                      <span className="rounded bg-paper px-2 py-1 font-semibold text-ink-2">{days}-day window</span>
                    </div>
                  </div>
                  <div className="grid lg:grid-cols-[minmax(0,1fr)_172px]">
                    <div className="px-3 py-4 sm:px-4">
                      {auditStats.isLoading && (
                        <div className="px-2 py-4">
                          <LoadingText />
                        </div>
                      )}
                      {auditStats.isError && <ErrorText message={errorMessage(auditStats.error)} />}
                      {auditStats.data && windowTotal === 0 && (
                        <p className="py-12 text-center text-sm text-muted">No audit events recorded in the last {days} days.</p>
                      )}
                      {auditStats.data && windowTotal > 0 && <AreaChart points={chartPoints} days={days} />}
                    </div>
                    <div className="hidden flex-col justify-center gap-4 border-l border-line bg-paper/60 px-4 py-4 lg:flex">
                      <div>
                        <div className="text-[10px] font-bold uppercase tracking-[0.14em] text-muted">Window total</div>
                        <div className="mt-1 flex items-baseline gap-1.5">
                          <span className="text-[24px] font-bold leading-none text-ink">{windowTotal.toLocaleString()}</span>
                          <span className="text-[11px] text-muted">events</span>
                        </div>
                      </div>
                      <div className="h-px bg-line" />
                      <div>
                        <div className="text-[10px] font-bold uppercase tracking-[0.14em] text-muted">Daily average</div>
                        <div className="mt-1 text-[20px] font-bold leading-none text-ink">{dailyAverage.toLocaleString()}</div>
                      </div>
                      <div className="h-px bg-line" />
                      <div>
                        <div className="text-[10px] font-bold uppercase tracking-[0.14em] text-muted">Peak day</div>
                        <div className="mt-1 text-[20px] font-bold leading-none text-ink">{peakDay?.count ?? 0}</div>
                        <div className="mt-1 text-[11px] text-muted">{peakDay?.label ?? "—"}</div>
                      </div>
                    </div>
                  </div>
                </section>
              )}

              {widgets.modules && (
                <DashPanel title="Audit by module" subtitle={`Share of events by module · last ${days} days`}>
                  <div className="px-5 pb-5">
                    {auditStats.isLoading && <LoadingText />}
                    {auditStats.isError && <ErrorText message={errorMessage(auditStats.error)} />}
                    {auditStats.data && filteredTotal === 0 && (
                      <p className="text-sm text-muted">
                        {moduleFilter ? "No events match the current module filter." : `No audit events recorded in the last ${days} days.`}
                      </p>
                    )}
                    {filteredTotal > 0 && (
                      <>
                        <div className="flex h-3.5 w-full overflow-hidden rounded-full bg-teal-soft">
                          {breakdownRows.map((row) => (
                            <div
                              key={row.name}
                              title={`${formatModuleLabel(row.name)}: ${row.count} events (${Math.round(row.share * 100)}%)`}
                              className="h-full border-r border-card last:border-r-0"
                              style={{ width: `${Math.max(row.share * 100, 0)}%`, backgroundColor: row.color }}
                            />
                          ))}
                        </div>
                        <ul className="mt-4 grid gap-x-6 gap-y-2 sm:grid-cols-2">
                          {breakdownRows.slice(0, 8).map((row) => (
                            <li key={row.name} className="flex items-center gap-2 text-xs">
                              <span className="h-2.5 w-2.5 shrink-0 rounded-sm" style={{ backgroundColor: row.color }} />
                              <span className="flex-1 truncate capitalize text-ink-2">{formatModuleLabel(row.name)}</span>
                              <span className="font-semibold text-ink">{row.count.toLocaleString()}</span>
                              <span className="w-10 text-right text-muted">{Math.round(row.share * 100)}%</span>
                            </li>
                          ))}
                        </ul>
                        {moduleFilter && (
                          <p className="mt-3 text-[11px] text-muted">
                            Filtered to {moduleFilter.length} module{moduleFilter.length === 1 ? "" : "s"}.
                          </p>
                        )}
                      </>
                    )}
                  </div>
                </DashPanel>
              )}

              {widgets.recent && (
                <DashPanel
                  title="Recent audit events"
                  subtitle="Latest 6 writes from the append-only audit log"
                  action={
                    <Link to="/audit" className="inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2">
                      View all
                      <ArrowUpRight size={13} aria-hidden="true" />
                    </Link>
                  }
                >
                  <div className="px-5 pb-5">
                    {auditRecent.isLoading && <LoadingText />}
                    {auditRecent.isError && <ErrorText message={errorMessage(auditRecent.error)} />}
                    {auditRecent.data && recentEvents.length === 0 && <p className="text-sm text-muted">No audit events recorded yet.</p>}
                    {recentEvents.length > 0 && (
                      <div className="overflow-x-auto">
                        <table className="w-full min-w-[560px] text-left text-xs">
                          <thead className="text-[10px] uppercase tracking-[0.1em] text-muted">
                            <tr>
                              <th className="rounded-l-md py-2 pl-3 pr-3 font-semibold">Event</th>
                              <th className="py-2 pr-3 font-semibold">Module</th>
                              <th className="py-2 pr-3 font-semibold">Actor</th>
                              <th className="rounded-r-md py-2 pr-3 font-semibold">When</th>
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
                                      className="inline-flex rounded px-2 py-0.5 text-[11px] font-semibold capitalize"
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
                  </div>
                </DashPanel>
              )}
            </>
          ) : (
            <DashPanel title="Jump back in" subtitle="Modules available for your role">
              <div className="space-y-2 px-5 pb-5">
                {visibleLinks.length === 0 && <p className="text-sm text-muted">No additional modules are enabled for your role.</p>}
                {visibleLinks.map((link) => {
                  const Icon = link.icon;
                  return (
                    <Link
                      key={link.to}
                      to={link.to}
                      className="flex items-center gap-3 rounded-md border border-line bg-paper/60 p-3 transition hover:border-teal/40 hover:bg-teal-soft/60"
                    >
                      <span className="grid h-10 w-10 shrink-0 place-items-center rounded-md bg-teal-soft text-teal">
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
            </DashPanel>
          )}
        </div>

        <div className="space-y-4 xl:col-span-4">
          {canReadApprovals && widgets.approvals && (
            <DashPanel
              title="Pending approvals"
              subtitle="Open tasks in your inbox by workflow stage"
              action={
                <Link
                  to="/approvals"
                  aria-label="Open approvals inbox"
                  className="grid h-8 w-8 place-items-center rounded-md text-muted transition hover:bg-teal-soft hover:text-teal"
                >
                  <ArrowUpRight size={16} aria-hidden="true" />
                </Link>
              }
            >
              <div className="px-5 pb-5">
                {approvals.isLoading && <LoadingText />}
                {approvals.isError && <ErrorText message={errorMessage(approvals.error)} />}
                {approvals.data && approvalsByStep.length === 0 && (
                  <p className="text-sm text-muted">No open tasks. Your inbox is clear.</p>
                )}
                <div className="space-y-4">
                  {approvalsByStep.map((item, index) => (
                    <div key={item.name}>
                      <div className="mb-1.5 flex items-center justify-between gap-2 text-[13px]">
                        <span className="flex min-w-0 items-center gap-2">
                          <span
                            aria-hidden="true"
                            className="h-2.5 w-2.5 shrink-0 rounded-sm"
                            style={{ backgroundColor: palette[index % palette.length] }}
                          />
                          <span className="truncate font-medium text-ink">{item.name}</span>
                        </span>
                        <span className="shrink-0 text-[11px] text-muted">
                          {item.count} task{item.count === 1 ? "" : "s"}
                        </span>
                      </div>
                      <div className="h-2 overflow-hidden rounded-full bg-teal-soft">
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
              </div>
            </DashPanel>
          )}

          {canReadAudit && widgets.mix && (
            <DashPanel title="Audit mix" subtitle={`Share of audit events by module · last ${days} days`}>
              <div className="px-5 pb-5">
                {auditStats.isLoading && <LoadingText />}
                {auditStats.isError && <ErrorText message={errorMessage(auditStats.error)} />}
                {auditStats.data && filteredTotal === 0 && <p className="text-sm text-muted">No events in this period.</p>}
                {donutSegments.length > 0 && (
                  <div className="space-y-5">
                    <DonutChart segments={donutSegments} total={filteredTotal} days={days} />
                    <ul className="space-y-2">
                      {donutSegments.map((segment) => (
                        <li key={segment.name} className="flex items-center gap-2 text-xs">
                          <span className="h-2.5 w-2.5 shrink-0 rounded-sm" style={{ backgroundColor: segment.color }} />
                          <span className="flex-1 truncate capitalize text-ink-2">{formatModuleLabel(segment.name)}</span>
                          <span className="font-semibold text-ink">{segment.count.toLocaleString()}</span>
                          <span className="w-9 text-right text-muted">{Math.round(segment.share * 100)}%</span>
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
              </div>
            </DashPanel>
          )}

          {widgets.system && (
            <DashPanel title="System overview" subtitle="Platform health and your security posture">
              <div className="px-5 pb-5">
                <ul className="space-y-3.5">
                  <li className="flex items-center gap-3">
                    <span className="grid h-9 w-9 shrink-0 place-items-center rounded-md bg-teal-soft text-teal">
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
                    <span className="grid h-9 w-9 shrink-0 place-items-center rounded-md bg-teal-soft text-teal">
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
                    <span className="grid h-9 w-9 shrink-0 place-items-center rounded-md bg-teal-soft text-teal">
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
                    <span className="grid h-9 w-9 shrink-0 place-items-center rounded-md bg-teal-soft text-teal">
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
              </div>
            </DashPanel>
          )}
        </div>
      </div>

      <p className="text-[11px] text-muted">
        All figures, charts and lists on this page are loaded live from the SERP backend API. Audit charts cover the last{" "}
        {days} days (UTC); hover a bar or slice for its exact value.
      </p>
    </div>
  );
}
