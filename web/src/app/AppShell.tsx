import { useQuery } from "@tanstack/react-query";
import {
  Activity,
  ArrowLeftRight,
  Bell,
  BookOpen,
  Boxes,
  Building2,
  Calculator,
  CalendarClock,
  ChartColumn,
  ChevronDown,
  ChevronRight,
  CircleHelp,
  ClipboardCheck,
  ClipboardList,
  Factory,
  FileSpreadsheet,
  FileText,
  GitBranch,
  HandCoins,
  Inbox,
  Landmark,
  LayoutDashboard,
  Layers,
  LogOut,
  MonitorSmartphone,
  Package,
  PackageCheck,
  QrCode,
  Receipt,
  ScanLine,
  ScrollText,
  Search,
  ShieldCheck,
  ShoppingBag,
  ShoppingCart,
  Truck,
  Users,
  Wallet,
  Wrench,
  type LucideIcon,
} from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { Link, NavLink, Outlet, useLocation, useNavigate } from "react-router";

import { ChangePasswordDialog } from "../components/ChangePasswordDialog";
import { MfaEnrollDialog } from "../components/MfaEnrollDialog";
import { SerpLogo } from "../components/SerpLogo";
import { ThemePalettePicker } from "../components/ThemePalettePicker";
import { ThemeToggle } from "../components/ThemeToggle";
import { Badge, Button } from "../components/ui";
import { FIXED_ASSET_READ_PERMISSIONS, SALES_READ_PERMISSIONS } from "../lib/access";
import { api, unwrap, type WorkflowTaskResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";

type NavItem = { to: string; label: string; icon: LucideIcon; end?: boolean; permissions?: readonly string[] };

type NavSection = { id: string; heading: string; icon: LucideIcon; items: NavItem[] };

const sections: NavSection[] = [
  {
    id: "operations",
    heading: "Operations",
    icon: LayoutDashboard,
    items: [
      { to: "/", label: "Dashboard", icon: LayoutDashboard, end: true },
      { to: "/approvals", label: "Approvals Inbox", icon: Inbox, permissions: ["workflow.task.read"] },
      { to: "/workflow", label: "Workflow Definitions", icon: GitBranch, permissions: ["workflow.definition.manage"] },
    ],
  },
  {
    id: "procurement",
    heading: "Procurement",
    icon: ShoppingCart,
    items: [
      { to: "/procurement/vendors", label: "Vendors", icon: Building2, permissions: ["procurement.vendor.read", "procurement.vendor.manage", "procurement.po.create", "procurement.grn.post", "procurement.invoice.capture", "finance.payment.propose"] },
      { to: "/procurement/requisitions", label: "Requisitions", icon: ClipboardList, permissions: ["procurement.pr.create", "procurement.po.create", "finance.gl.read"] },
      { to: "/procurement/purchase-orders", label: "Purchase Orders", icon: ShoppingCart, permissions: ["procurement.po.create", "procurement.po.confirm", "procurement.grn.post", "procurement.invoice.capture", "finance.gl.read"] },
      { to: "/procurement/goods-receipts", label: "Goods Receipts", icon: PackageCheck, permissions: ["procurement.grn.post", "procurement.po.create", "procurement.invoice.capture", "finance.gl.read"] },
      { to: "/procurement/three-way-match", label: "Three-Way Match", icon: FileText, permissions: ["procurement.invoice.capture", "procurement.invoice.release", "finance.payment.propose", "finance.gl.read"] },
      { to: "/procurement/payment-proposals", label: "Payment Proposals", icon: HandCoins, permissions: ["finance.payment.propose", "finance.payment.approve", "finance.gl.read"] },
    ],
  },
  {
    id: "sales",
    heading: "Sales",
    icon: ShoppingBag,
    items: [
      { to: "/sales/customers", label: "Customers & Pricing", icon: Users, permissions: SALES_READ_PERMISSIONS },
      { to: "/sales/quotations", label: "Quotations & Orders", icon: ShoppingBag, permissions: SALES_READ_PERMISSIONS },
      { to: "/sales/fulfilment", label: "Deliveries & Invoices", icon: Truck, permissions: SALES_READ_PERMISSIONS },
      { to: "/sales/collections", label: "Collections & AR", icon: Receipt, permissions: SALES_READ_PERMISSIONS },
    ],
  },
  {
    id: "inventory",
    heading: "Inventory",
    icon: Package,
    items: [
      { to: "/inventory/stock", label: "Stock On-hand", icon: Package, permissions: ["inventory.stock.read"] },
      { to: "/inventory/ledger", label: "Stock Ledger", icon: BookOpen, permissions: ["inventory.stock.read"] },
      { to: "/inventory/transfers", label: "Transfers", icon: ArrowLeftRight, permissions: ["inventory.stock.read"] },
      { to: "/inventory/counts", label: "Counts & Replenishment", icon: ClipboardCheck, permissions: ["inventory.stock.read"] },
      { to: "/inventory/masters", label: "Item & Location Masters", icon: Layers, permissions: ["inventory.master.manage"] },
    ],
  },
  {
    id: "production",
    heading: "Production",
    icon: Factory,
    items: [
      { to: "/production/orders", label: "Production Orders", icon: Factory, permissions: ["production.order.read", "production.order.manage", "production.bom.manage"] },
      { to: "/production/boms", label: "BOM & Routing", icon: Layers, permissions: ["production.order.read", "production.order.manage", "production.bom.manage"] },
      { to: "/production/mrp", label: "MRP & Shortages", icon: ClipboardList, permissions: ["production.order.read", "production.order.manage", "production.bom.manage"] },
      { to: "/production/costing", label: "Costing & Variance", icon: Calculator, permissions: ["production.order.read", "production.order.manage", "production.bom.manage"] },
    ],
  },
  {
    id: "maintenance",
    heading: "Maintenance",
    icon: Wrench,
    items: [
      { to: "/maintenance", label: "Maintenance Board", icon: Wrench, end: true, permissions: ["maintenance.workorder.read", "maintenance.workorder.manage", "maintenance.asset.manage"] },
      { to: "/maintenance/assets", label: "Asset Register", icon: Boxes, permissions: ["maintenance.workorder.read", "maintenance.workorder.manage", "maintenance.asset.manage"] },
      { to: "/maintenance/health", label: "Machine Health", icon: Activity, permissions: ["maintenance.workorder.read", "maintenance.workorder.manage", "maintenance.asset.manage"] },
    ],
  },
  {
    id: "trace",
    heading: "Track & Trace",
    icon: QrCode,
    items: [
      { to: "/trace", label: "Trace Control Tower", icon: ScanLine, end: true, permissions: ["trace.tower.read", "trace.unit.read", "trace.master.manage", "trace.receipt.post"] },
      { to: "/trace/explorer", label: "Trace Explorer", icon: Search, permissions: ["trace.unit.read", "trace.tower.read", "trace.master.manage", "trace.receipt.post"] },
      { to: "/trace/scans", label: "Scan Console", icon: ScanLine, permissions: ["trace.scan.write", "trace.unit.read", "trace.tower.read", "trace.master.manage"] },
      { to: "/trace/packing", label: "Serials & Packing", icon: Package, permissions: ["trace.receipt.post", "trace.label.print", "trace.master.manage", "trace.unit.read"] },
      { to: "/trace/decommission", label: "Decommission Register", icon: Boxes, permissions: ["trace.unit.read", "trace.decommission.approve", "trace.master.manage", "trace.tower.read"] },
    ],
  },
  {
    id: "quality",
    heading: "Quality",
    icon: ShieldCheck,
    items: [
      { to: "/quality/inspections", label: "Inspections", icon: ClipboardCheck, permissions: ["quality.inspection.record", "quality.master.manage", "quality.ncm.manage", "quality.analytics.read"] },
      { to: "/quality/ncm", label: "NCM / CAPA", icon: FileText, permissions: ["quality.ncm.manage", "quality.inspection.record", "quality.master.manage", "quality.analytics.read"] },
      { to: "/quality/analytics", label: "Quality Analytics", icon: Activity, permissions: ["quality.analytics.read", "quality.ncm.manage", "quality.inspection.record", "quality.master.manage"] },
    ],
  },
  {
    id: "finance",
    heading: "Finance",
    icon: Landmark,
    items: [
      { to: "/finance", label: "Finance Overview", icon: Landmark, end: true, permissions: ["finance.gl.read"] },
      { to: "/finance/journals", label: "Journals", icon: ScrollText, permissions: ["finance.gl.read"] },
      { to: "/finance/budgets", label: "Budgets", icon: Wallet, permissions: ["finance.gl.read", "finance.budget.manage"] },
      { to: "/finance/fixed-assets", label: "Fixed Assets", icon: Boxes, permissions: FIXED_ASSET_READ_PERMISSIONS },
      { to: "/finance/masters", label: "Accounts & Periods", icon: CalendarClock, permissions: ["finance.gl.read", "finance.coa.manage", "finance.period.manage"] },
    ],
  },
  {
    id: "reports",
    heading: "Reports",
    icon: ChartColumn,
    items: [
      { to: "/reports", label: "Executive Dashboard", icon: ChartColumn, end: true, permissions: ["reporting.read"] },
      { to: "/reports/operations", label: "Operational Reports", icon: FileSpreadsheet, permissions: ["reporting.read"] },
    ],
  },
  {
    id: "administration",
    heading: "Administration",
    icon: ShieldCheck,
    items: [
      { to: "/admin/users", label: "Users", icon: Users, permissions: ["iam.user.manage"] },
      { to: "/admin/roles", label: "Roles & Permissions", icon: ShieldCheck, permissions: ["iam.role.manage"] },
      { to: "/admin/sessions", label: "Sessions Monitor", icon: MonitorSmartphone, permissions: ["iam.session.read"] },
      { to: "/audit", label: "Audit Explorer", icon: ScrollText, permissions: ["audit.read"] },
    ],
  },
];

function isItemActive(item: NavItem, pathname: string) {
  return item.end ? pathname === item.to : pathname === item.to || pathname.startsWith(`${item.to}/`);
}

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
  const setupRequired = mustChangePassword || mfaEnrollmentRequired;
  const approvals = useQuery({
    queryKey: ["approvals", "me"],
    enabled: canReadApprovals && !setupRequired,
    queryFn: () => unwrap<WorkflowTaskResponse[]>(api.GET("/api/v1/approvals", { params: { query: { assignee: "me" } } })),
  });
  const openApprovals = approvals.data?.length ?? 0;

  const visibleSections = useMemo(
    () =>
      sections
        .map((section) => ({
          ...section,
          items: section.items.filter((item) => !item.permissions || item.permissions.some((permission) => hasPermission(permission))),
        }))
        .filter((section) => section.items.length > 0),
    [hasPermission],
  );
  const visibleItems = useMemo(() => visibleSections.flatMap((section) => section.items), [visibleSections]);

  const activeSection = useMemo(
    () => visibleSections.find((section) => section.items.some((item) => isItemActive(item, location.pathname))),
    [location.pathname, visibleSections],
  );

  const currentTitle = visibleItems.find((item) => isItemActive(item, location.pathname))?.label ?? "Dashboard";

  const trimmedSearch = searchQuery.trim().toLowerCase();
  const searchResults = useMemo(
    () => (trimmedSearch ? visibleItems.filter((item) => item.label.toLowerCase().includes(trimmedSearch)) : []),
    [trimmedSearch, visibleItems],
  );

  useEffect(() => {
    if (mustChangePassword) {
      setPasswordOpen(true);
    } else if (mfaEnrollmentRequired) {
      setMfaSetupOpen(true);
    }
  }, [mustChangePassword, mfaEnrollmentRequired]);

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
      <aside
        aria-label="Module shortcuts"
        className="shell-rail sticky top-0 z-30 hidden h-screen w-[72px] shrink-0 flex-col items-center py-4 text-white md:flex"
      >
        <div aria-hidden="true" className="h-16 shrink-0" />
        <div className="flex flex-1 flex-col items-center gap-3">
          {visibleSections.map((section) => {
            const Icon = section.icon;
            const active = activeSection?.id === section.id;
            return (
              <button
                key={section.id}
                type="button"
                title={section.heading}
                aria-label={`Open ${section.heading}`}
                aria-pressed={active}
                onClick={() => navigate(section.items[0].to)}
                className={`relative grid h-11 w-11 place-items-center rounded-full transition focus:outline-none focus-visible:ring-2 focus-visible:ring-white/70 ${
                  active
                    ? "bg-white text-[#3f4b9e] shadow-[0_12px_24px_-12px_rgba(8,14,56,0.85)]"
                    : "bg-white/10 text-white/85 hover:bg-white/20 hover:text-white"
                }`}
              >
                <Icon size={20} aria-hidden="true" />
                {active && (
                  <span aria-hidden="true" className="absolute -left-[14px] top-1/2 h-7 w-[3px] -translate-y-1/2 rounded-r-full bg-white" />
                )}
              </button>
            );
          })}
        </div>
        <a
          href="/scalar"
          target="_blank"
          rel="noreferrer"
          title="API documentation"
          aria-label="API documentation"
          className="grid h-10 w-10 place-items-center rounded-full bg-white/10 text-white/80 transition hover:bg-white/20 hover:text-white"
        >
          <CircleHelp size={18} aria-hidden="true" />
        </a>
      </aside>

      <aside className="shell-sidebar sticky top-0 hidden h-screen w-64 shrink-0 flex-col border-r border-line md:flex">
        <div className="flex h-16 items-center gap-2.5 border-b border-line px-4">
          <SerpLogo size={34} />
          <div className="min-w-0 flex-1 leading-tight">
            <div className="text-[17px] font-bold tracking-[0.03em] text-ink">SERP</div>
            <div className="truncate text-[10px] font-medium text-muted">Enterprise Resource Planning</div>
          </div>
          <ChevronRight size={15} className="shrink-0 rotate-180 text-muted" aria-hidden="true" />
        </div>
        <nav className="flex-1 space-y-5 overflow-y-auto px-3 py-4" aria-label="Main navigation">
          {visibleSections.map((section) => (
            <div key={section.heading}>
              <div className="mb-1.5 flex items-center gap-2 px-3">
                <span aria-hidden="true" className="h-1.5 w-1.5 rounded-full bg-teal/45" />
                <span className="text-[10px] font-bold uppercase tracking-[0.16em] text-muted">{section.heading}</span>
              </div>
              <div className="space-y-0.5">
                {section.items.map((item) => {
                  const Icon = item.icon;
                  return (
                    <NavLink
                      key={item.to}
                      to={item.to}
                      end={item.end}
                      className={({ isActive }) =>
                        `flex items-center gap-2.5 rounded-md px-3 py-2.5 text-[13px] font-medium transition ${
                          isActive
                            ? "bg-teal text-white shadow-[0_10px_22px_-14px_color-mix(in_srgb,var(--color-teal)_85%,transparent)]"
                            : "text-ink-2 hover:bg-teal-soft hover:text-teal"
                        }`
                      }
                    >
                      {({ isActive }) => (
                        <>
                          <Icon size={17} aria-hidden="true" className="shrink-0" />
                          <span className="min-w-0 flex-1 truncate">{item.label}</span>
                          {isActive && <ChevronRight size={15} aria-hidden="true" className="shrink-0 opacity-85" />}
                        </>
                      )}
                    </NavLink>
                  );
                })}
              </div>
            </div>
          ))}
        </nav>
        <div className="m-3 rounded-md border border-line bg-paper p-3.5">
          <div className="flex items-center gap-2 text-[13px] font-semibold text-ink">
            <span className="grid h-7 w-7 place-items-center rounded-md bg-teal-soft text-teal">
              <CircleHelp size={15} aria-hidden="true" />
            </span>
            Need help?
          </div>
          <p className="mt-2 text-xs leading-relaxed text-muted">Browse the live API reference and try endpoints with Scalar.</p>
          <a
            href="/scalar"
            target="_blank"
            rel="noreferrer"
            className="mt-2.5 inline-flex items-center gap-1 text-xs font-semibold text-teal hover:text-teal-2"
          >
            Open API reference
            <ChevronRight size={13} aria-hidden="true" />
          </a>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="shell-topbar sticky top-0 z-30 flex min-h-14 flex-wrap items-center gap-2 px-3 py-2 text-white shadow-[0_10px_28px_-20px_rgba(23,30,80,0.85)] lg:flex-nowrap lg:px-5">
          <div className="flex min-w-0 items-center gap-2.5">
            <span className="flex items-center gap-2 md:hidden">
              <SerpLogo size={24} />
              <span className="text-sm font-bold tracking-wide">SERP</span>
            </span>
            <div className="hidden items-center gap-2 rounded-md border border-white/15 bg-white/10 px-2.5 py-1.5 sm:flex">
              <Boxes size={14} aria-hidden="true" className="text-white/80" />
              <div className="leading-tight">
                <div className="text-[9px] font-semibold uppercase tracking-[0.16em] text-white/55">Choose a system</div>
                <div className="flex items-center gap-1 text-xs font-semibold">
                  SERP
                  <ChevronDown size={12} aria-hidden="true" className="text-white/65" />
                </div>
              </div>
            </div>
            <div className="hidden min-w-0 leading-tight lg:block">
              <div className="text-[9px] font-semibold uppercase tracking-[0.18em] text-white/55">
                {activeSection?.heading ?? "Operations"}
              </div>
              <div className="truncate text-sm font-semibold">{currentTitle}</div>
            </div>
          </div>

          <div ref={searchWrapRef} className="relative order-last w-full min-w-0 flex-1 sm:order-none sm:max-w-sm md:ml-2">
            <Search size={15} aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-white/55" />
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
              className="h-9 w-full rounded-md border border-white/15 bg-white/10 pl-9 pr-9 text-sm text-white outline-none transition placeholder:text-white/50 focus:border-white/40 focus:bg-white/20"
            />
            {!searchQuery && (
              <kbd className="pointer-events-none absolute right-2.5 top-1/2 hidden -translate-y-1/2 rounded border border-white/20 bg-white/10 px-1.5 py-0.5 font-mono text-[10px] font-medium text-white/70 sm:block">
                /
              </kbd>
            )}
            {searchOpen && trimmedSearch.length > 0 && (
              <div className="absolute left-0 right-0 top-full z-40 mt-2 overflow-hidden rounded-lg border border-line bg-card p-1.5 text-ink shadow-xl">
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
                        className="flex items-center gap-2.5 rounded-md px-3 py-2 text-sm text-ink-2 transition hover:bg-teal-soft hover:text-teal"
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

          <div className="ml-auto flex shrink-0 items-center gap-1.5">
            {mustChangePassword && <Badge tone="warn">Password change required</Badge>}
            {mfaEnrollmentRequired && <Badge tone="warn">Authenticator setup required</Badge>}
            {canReadApprovals && (
              <Link
                to="/approvals"
                aria-label={openApprovals > 0 ? `Open approvals (${openApprovals})` : "Open approvals"}
                title="Open approvals"
                className="relative grid h-9 w-9 place-items-center rounded-md text-white/85 transition hover:bg-white/15 hover:text-white"
              >
                <Bell size={17} aria-hidden="true" />
                {openApprovals > 0 && (
                  <span className="absolute -right-0.5 -top-0.5 grid h-4 min-w-4 place-items-center rounded-full bg-[#e25555] px-1 text-[10px] font-bold leading-none text-white ring-2 ring-[#404c9f]">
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
              className="grid h-9 w-9 place-items-center rounded-md text-white/85 transition hover:bg-white/15 hover:text-white"
            >
              <CircleHelp size={17} aria-hidden="true" />
            </a>
            <ThemePalettePicker className="inline-flex h-9 w-9 items-center justify-center rounded-md border border-white/15 bg-white/10 text-white transition hover:bg-white/20 focus:outline-none focus-visible:ring-2 focus-visible:ring-white/60" />
            <ThemeToggle className="inline-flex h-9 w-9 items-center justify-center rounded-md border border-white/15 bg-white/10 text-white transition hover:bg-white/20 focus:outline-none focus-visible:ring-2 focus-visible:ring-white/60" />
            <div className="mx-1 hidden h-7 w-px bg-white/20 sm:block" />
            <div className="flex items-center gap-2">
              <span className="grid h-9 w-9 place-items-center rounded-full border border-white/25 bg-white text-xs font-bold text-teal">
                {initials}
              </span>
              <div className="hidden text-left leading-tight xl:block">
                <div className="text-[13px] font-medium text-white">{user?.name}</div>
                <div className="text-[11px] text-white/65">{user?.roles[0] ?? "Member"}</div>
              </div>
            </div>
            <button
              type="button"
              onClick={() => void logout()}
              aria-label="Sign out"
              title="Sign out"
              className="grid h-9 w-9 place-items-center rounded-md text-white/85 transition hover:bg-white/15 hover:text-white focus:outline-none focus-visible:ring-2 focus-visible:ring-white/60"
            >
              <LogOut size={17} aria-hidden="true" />
            </button>
          </div>
        </header>

        <main className="flex min-h-0 flex-1 flex-col">
          <div className="flex-1 p-4 sm:p-5 lg:p-6">
            {setupRequired ? (
              <div className="mx-auto flex min-h-[40vh] max-w-md flex-col items-center justify-center gap-3 rounded-lg border border-line bg-card p-8 text-center shadow-sm">
                <span className="grid h-12 w-12 place-items-center rounded-full bg-teal-soft text-teal">
                  <ShieldCheck size={22} aria-hidden="true" />
                </span>
                <h2 className="text-lg font-semibold text-ink">
                  {mustChangePassword ? "Change your password to continue" : "Set up multi-factor authentication"}
                </h2>
                <p className="text-sm leading-relaxed text-muted">
                  {mustChangePassword
                    ? "Your account is using a temporary password. Change it before accessing the rest of SERP."
                    : "Your role requires MFA. Set up an authenticator app before accessing the rest of SERP."}
                </p>
                <Button variant="secondary" onClick={() => (mustChangePassword ? setPasswordOpen(true) : setMfaSetupOpen(true))}>
                  {mustChangePassword ? "Change password" : "Set up authenticator"}
                </Button>
              </div>
            ) : (
              <Outlet />
            )}
          </div>
          <footer className="border-t border-line bg-card/60 px-5 py-5 text-center">
            <div className="flex flex-wrap items-center justify-center gap-x-5 gap-y-1 text-[11px] font-medium text-muted">
              <a href="/scalar" target="_blank" rel="noreferrer" className="transition hover:text-teal">
                API Documentation
              </a>
              <a href="/health/ready" target="_blank" rel="noreferrer" className="transition hover:text-teal">
                System Status
              </a>
              <span>Enterprise Resource Planning</span>
            </div>
            <div className="mt-3 flex items-center justify-center gap-2.5">
              <SerpLogo size={26} />
              <span className="text-[11px] text-muted">© {new Date().getFullYear()} SERP · Enterprise Resource Planning</span>
            </div>
          </footer>
        </main>
      </div>

      <MfaEnrollDialog open={mfaSetupOpen} onClose={() => setMfaSetupOpen(false)} />
      <ChangePasswordDialog open={passwordOpen} onClose={() => setPasswordOpen(false)} />
    </div>
  );
}
