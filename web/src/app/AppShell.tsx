import { useState } from "react";
import { NavLink, Outlet } from "react-router";

import { ChangePasswordDialog } from "../components/ChangePasswordDialog";
import { MfaEnrollDialog } from "../components/MfaEnrollDialog";
import { Badge, Button } from "../components/ui";
import { useAuth } from "../lib/auth/AuthContext";

type NavItem = { to: string; label: string; end?: boolean; permission?: string };

const sections: { heading: string; items: NavItem[] }[] = [
  {
    heading: "Operations",
    items: [
      { to: "/", label: "Dashboard", end: true },
      { to: "/approvals", label: "Approvals Inbox", permission: "workflow.task.read" },
      { to: "/workflow", label: "Workflow Definitions", permission: "workflow.definition.manage" },
    ],
  },
  {
    heading: "Administration",
    items: [
      { to: "/admin/users", label: "Users", permission: "iam.user.manage" },
      { to: "/admin/roles", label: "Roles & Permissions", permission: "iam.role.manage" },
      { to: "/admin/sessions", label: "Sessions Monitor", permission: "iam.session.read" },
      { to: "/audit", label: "Audit Explorer", permission: "audit.read" },
    ],
  },
];

export function AppShell() {
  const { user, mustChangePassword, mfaEnrollmentRequired, logout, hasPermission } = useAuth();
  const [mfaSetupOpen, setMfaSetupOpen] = useState(false);
  const [passwordOpen, setPasswordOpen] = useState(false);
  const initials =
    (user?.name ?? "?")
      .split(/\s+/)
      .map((part) => part[0])
      .slice(0, 2)
      .join("")
      .toUpperCase() || "?";

  return (
    <div className="flex min-h-screen">
      <aside className="hidden w-60 shrink-0 border-r border-line bg-card px-3 py-4 md:block">
        <div className="mb-6 px-2 font-mono text-xs font-semibold tracking-[0.18em] text-teal">SANTECHTURE</div>
        <nav className="space-y-5">
          {sections.map((section) => {
            const items = section.items.filter((item) => !item.permission || hasPermission(item.permission));
            if (items.length === 0) {
              return null;
            }
            return (
              <div key={section.heading}>
                <div className="mb-1 px-2 font-mono text-[10px] uppercase tracking-[0.16em] text-muted">{section.heading}</div>
                <div className="space-y-0.5">
                  {items.map((item) => (
                    <NavLink
                      key={item.to}
                      to={item.to}
                      end={item.end}
                      className={({ isActive }) =>
                        `block rounded-md px-2 py-1.5 text-sm ${
                          isActive ? "bg-teal-soft font-medium text-teal-2" : "text-ink-2 hover:bg-paper"
                        }`
                      }
                    >
                      {item.label}
                    </NavLink>
                  ))}
                </div>
              </div>
            );
          })}
        </nav>
      </aside>
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-14 items-center justify-between gap-4 border-b border-line bg-card px-5">
          <div className="flex items-center gap-2 text-sm text-muted">
            <span>Org: Head Office</span>
            {mustChangePassword && <Badge tone="warn">Password change required</Badge>}
          </div>
          <div className="flex items-center gap-3 text-sm">
            {mfaEnrollmentRequired && (
              <Button variant="secondary" onClick={() => setMfaSetupOpen(true)}>
                Set up authenticator
              </Button>
            )}
            {mustChangePassword && (
              <Button variant="secondary" onClick={() => setPasswordOpen(true)}>
                Change password
              </Button>
            )}
            <div className="text-right">
              <div className="text-sm font-medium">{user?.name}</div>
              <div className="text-xs text-muted">{user?.email}</div>
            </div>
            <span className="rounded-full bg-teal-soft px-2 py-1 font-mono text-xs text-teal-2">{initials}</span>
            <Button variant="ghost" onClick={() => void logout()}>
              Sign out
            </Button>
          </div>
        </header>
        <main className="flex-1 p-6">
          <Outlet />
        </main>
      </div>
      <MfaEnrollDialog open={mfaSetupOpen} onClose={() => setMfaSetupOpen(false)} />
      <ChangePasswordDialog open={passwordOpen} onClose={() => setPasswordOpen(false)} />
    </div>
  );
}
