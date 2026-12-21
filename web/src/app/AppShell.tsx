import { useQuery } from "@tanstack/react-query";
import {
  ArrowUpRight,
  Bell,
  Boxes,
  CircleHelp,
  GitBranch,
  Inbox,
  KeyRound,
  LayoutDashboard,
  LogOut,
  MonitorSmartphone,
  ScrollText,
  Search,
  ShieldCheck,
  Users,
  type LucideIcon,
} from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { Link, NavLink, Outlet, useLocation, useNavigate } from "react-router";

import { ChangePasswordDialog } from "../components/ChangePasswordDialog";
import { MfaEnrollDialog } from "../components/MfaEnrollDialog";
import { ThemeToggle } from "../components/ThemeToggle";
import { Badge, Button } from "../components/ui";
import { api, unwrap, type WorkflowTaskResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";

type NavItem = { to: string; label: string; icon: LucideIcon; end?: boolean; permission?: string };

const sections: { heading: string; items: NavItem[] }[] = [
  {
    heading: "Operations",
    items: [
      { to: "/", label: "Dashboard", icon: LayoutDashboard, end: true },
      { to: "/approvals", label: "Approvals Inbox", icon: Inbox, permission: "workflow.task.read" },
      { to: "/workflow", label: "Workflow Definitions", icon: GitBranch, permission: "workflow.definition.manage" },
    ],
  },
  {
    heading: "Administration",
    items: [
      { to: "/admin/users", label: "Users", icon: Users, permission: "iam.user.manage" },
      { to: "/admin/roles", label: "Roles & Permissions", icon: ShieldCheck, permission: "iam.role.manage" },
      { to: "/admin/sessions", label: "Sessions Monitor", icon: MonitorSmartphone, permission: "iam.session.read" },
      { to: "/audit", label: "Audit Explorer", icon: ScrollText, permission: "audit.read" },
    ],
  },
];

export function AppShell() {
  const { user, mustChangePassword, mfaEnrollmentRequired, logout, hasPermission } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();
  const [mfaSetupOpen, setMfaSetupOpen] = useState(false);
  const [passwordOpen, setPasswordOpen] = useState(false);
  const [searchQuery, setSearchQuery] = useState("");
  const [searchOpen, setSearchOpen] = useState(false);
  const searchInputRef = useRef<HTMLInputElement>(null);
  const searchWrapRef = useRef<HTMLDivElement>(null);

  const canReadApprovals = hasPermission("workflow.task.read");
  const approvals = useQuery({
    queryKey: ["approvals", "me"],
    enabled: canReadApprovals,
    queryFn: () => unwrap<WorkflowTaskResponse[]>(api.GET("/api/v1/approvals", { params: { query: { assignee: "me" } } })),
  });
  const openApprovals = approvals.data?.length ?? 0;

  const visibleSections = useMemo(
    () =>
      sections
        .map((section) => ({
          ...section,
          items: section.items.filter((item) => !item.permission || hasPermission(item.permission)),
        }))
        .filter((section) => section.items.length > 0),
    [hasPermission],
  );
  const visibleItems = useMemo(() => visibleSections.flatMap((section) => section.items), [visibleSections]);

  const currentTitle =
    visibleItems.find((item) =>
      item.end ? location.pathname === item.to : location.pathname === item.to || location.pathname.startsWith(`${item.to}/`),
    )?.label ?? "Dashboard";

  const trimmedSearch = searchQuery.trim().toLowerCase();
  const searchResults = useMemo(
    () => (trimmedSearch ? visibleItems.filter((item) => item.label.toLowerCase().includes(trimmedSearch)) : []),
    [trimmedSearch, visibleItems],
  );

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.key !== "/" || event.metaKey || event.ctrlKey || event.altKey) {
        return;
      }
      const target = event.target as HTMLElement | null;
      const tag = target?.tagName?.toLowerCase();
      if (tag === "input" || tag === "textarea" || tag === "select" || target?.isContentEditable) {
        return;
      }
      event.preventDefault();
      searchInputRef.current?.focus();
    }
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  useEffect(() => {
    function onPointerDown(event: MouseEvent) {
      if (searchWrapRef.current && !searchWrapRef.current.contains(event.target as Node)) {
        setSearchOpen(false);
      }
    }
    document.addEventListener("mousedown", onPointerDown);
    return () => document.removeEventListener("mousedown", onPointerDown);
  }, []);

  function closeSearch() {
    setSearchQuery("");
    setSearchOpen(false);
    searchInputRef.current?.blur();
  }

  const initials =
    (user?.name ?? "?")
      .split(/\s+/)
      .map((part) => part[0])
      .slice(0, 2)
      .join("")
      .toUpperCase() || "?";

  return (
    <div className="flex min-h-screen bg-paper">
      <aside className="sticky top-0 hidden h-screen w-60 shrink-0 flex-col border-r border-line bg-card md:flex">
        <div className="flex h-16 items-center gap-2.5 px-5">
          <span className="grid h-9 w-9 place-items-center rounded-xl bg-teal text-white shadow-sm shadow-teal/30">
            <Boxes size={19} aria-hidden="true" />
          </span>
          <div className="leading-tight">
            <div className="text-[15px] font-bold tracking-tight text-ink">Santechture</div>
            <div className="text-[10px] font-semibold uppercase tracking-[0.16em] text-muted">ERP Suite</div>
          </div>
        </div>
        <nav className="flex-1 space-y-5 overflow-y-auto px-3 py-3" aria-label="Main navigation">
          {visibleSections.map((section) => (
            <div key={section.heading}>
              <div className="mb-1.5 px-3 text-[10px] font-semibold uppercase tracking-[0.14em] text-muted">
                {section.heading}
              </div>
              <div className="space-y-1">
                {section.items.map((item) => {
                  const Icon = item.icon;
                  return (
                    <NavLink
                      key={item.to}
                      to={item.to}
                      end={item.end}
                      className={({ isActive }) =>
                        `flex items-center gap-2.5 rounded-xl px-3 py-2.5 text-sm font-medium transition ${
                          isActive
                            ? "bg-teal text-white shadow-sm shadow-teal/25"
                            : "text-ink-2 hover:bg-teal-soft hover:text-teal"
                        }`
                      }
                    >
                      <Icon size={18} aria-hidden="true" />
                      <span className="truncate">{item.label}</span>
                    </NavLink>
                  );
                })}
              </div>
            </div>
          ))}
        </nav>
        <div className="m-3 rounded-2xl border border-line bg-paper p-4">
          <div className="flex items-center gap-2 text-sm font-semibold text-ink">
            <span className="grid h-7 w-7 place-items-center rounded-lg bg-teal-soft text-teal">
              <CircleHelp size={15} aria-hidden="true" />
            </span>
            Need help?
          </div>
          <p className="mt-2 text-xs leading-relaxed text-muted">
            Browse the live API reference and try endpoints with Scalar.
          </p>
          <a
            href="/scalar"
            target="_blank"
            rel="noreferrer"
            className="mt-3 inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2"
          >
            Open API reference
            <ArrowUpRight size={13} aria-hidden="true" />
          </a>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-20 flex h-16 items-center gap-3 border-b border-line bg-card/95 px-4 backdrop-blur lg:px-6">
          <span className="hidden shrink-0 text-base font-semibold tracking-tight text-ink lg:block">{currentTitle}</span>

          <div ref={searchWrapRef} className="relative mx-auto w-full min-w-0 max-w-md flex-1">
            <Search
              size={16}
              aria-hidden="true"
              className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted"
            />
            <input
              ref={searchInputRef}
              value={searchQuery}
              onChange={(event) => {
                setSearchQuery(event.target.value);
                setSearchOpen(true);
              }}
              onFocus={() => setSearchOpen(true)}
              onKeyDown={(event) => {
                if (event.key === "Enter" && searchResults[0]) {
                  event.preventDefault();
                  navigate(searchResults[0].to);
                  closeSearch();
                }
                if (event.key === "Escape") {
                  closeSearch();
                }
              }}
              placeholder="Search modules…"
              aria-label="Search modules"
              className="h-10 w-full rounded-xl border border-line bg-paper pl-9 pr-10 text-sm text-ink outline-none transition placeholder:text-muted focus:border-teal focus:bg-card focus:ring-2 focus:ring-teal/15"
            />
            {!searchQuery && (
              <kbd className="pointer-events-none absolute right-3 top-1/2 hidden -translate-y-1/2 rounded-md border border-line bg-card px-1.5 py-0.5 font-mono text-[10px] font-medium text-muted sm:block">
                /
              </kbd>
            )}
            {searchOpen && trimmedSearch.length > 0 && (
              <div className="absolute left-0 right-0 top-full z-40 mt-2 overflow-hidden rounded-xl border border-line bg-card p-1.5 shadow-xl">
                {searchResults.length === 0 ? (
                  <p className="px-3 py-2 text-sm text-muted">No modules match “{searchQuery.trim()}”.</p>
                ) : (
                  searchResults.map((item) => {
                    const Icon = item.icon;
                    return (
                      <Link
                        key={item.to}
                        to={item.to}
                        onClick={closeSearch}
                        className="flex items-center gap-2.5 rounded-lg px-3 py-2 text-sm text-ink-2 transition hover:bg-teal-soft hover:text-teal"
                      >
                        <Icon size={16} aria-hidden="true" />
                        {item.label}
                      </Link>
                    );
                  })
                )}
              </div>
            )}
          </div>

          <div className="flex shrink-0 items-center gap-1.5">
            {canReadApprovals && (
              <Link
                to="/approvals"
                aria-label={openApprovals > 0 ? `Open approvals (${openApprovals})` : "Open approvals"}
                title="Open approvals"
                className="relative grid h-9 w-9 place-items-center rounded-full text-ink-2 transition hover:bg-teal-soft hover:text-teal"
              >
                <Bell size={17} aria-hidden="true" />
                {openApprovals > 0 && (
                  <span className="absolute right-0.5 top-0.5 grid h-4 min-w-4 place-items-center rounded-full bg-danger px-1 text-[10px] font-semibold leading-none text-white">
                    {openApprovals > 9 ? "9+" : openApprovals}
                  </span>
                )}
              </Link>
            )}
            <a
              href="/scalar"
              target="_blank"
              rel="noreferrer"
              aria-label="API reference"
              title="API reference"
              className="grid h-9 w-9 place-items-center rounded-full text-ink-2 transition hover:bg-teal-soft hover:text-teal"
            >
              <CircleHelp size={17} aria-hidden="true" />
            </a>
            <ThemeToggle />
            {mustChangePassword && <Badge tone="warn">Password change required</Badge>}
            {mfaEnrollmentRequired && (
              <Button variant="secondary" size="sm" onClick={() => setMfaSetupOpen(true)}>
                <ShieldCheck size={14} aria-hidden="true" />
                Set up authenticator
              </Button>
            )}
            {mustChangePassword && (
              <Button variant="secondary" size="sm" onClick={() => setPasswordOpen(true)}>
                <KeyRound size={14} aria-hidden="true" />
                Change password
              </Button>
            )}
            <div className="mx-1 hidden h-8 w-px bg-line sm:block" />
            <div className="flex items-center gap-2.5">
              <span className="grid h-9 w-9 place-items-center rounded-full bg-teal-soft text-xs font-semibold text-teal">
                {initials}
              </span>
              <div className="hidden text-left leading-tight xl:block">
                <div className="text-sm font-medium text-ink">{user?.name}</div>
                <div className="text-[11px] text-muted">{user?.roles[0] ?? "Member"}</div>
              </div>
            </div>
            <button
              type="button"
              onClick={() => void logout()}
              aria-label="Sign out"
              title="Sign out"
              className="grid h-9 w-9 place-items-center rounded-full text-ink-2 transition hover:bg-danger/10 hover:text-danger focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40"
            >
              <LogOut size={17} aria-hidden="true" />
            </button>
          </div>
        </header>
        <main className="flex-1 p-5 lg:p-6">
          <Outlet />
        </main>
      </div>

      <MfaEnrollDialog open={mfaSetupOpen} onClose={() => setMfaSetupOpen(false)} />
      <ChangePasswordDialog open={passwordOpen} onClose={() => setPasswordOpen(false)} />
    </div>
  );
}
