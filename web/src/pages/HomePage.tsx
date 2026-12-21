import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";

import { Badge, Card, PageHeader } from "../components/ui";
import { useAuth } from "../lib/auth/AuthContext";

async function fetchReadiness() {
  const response = await fetch("/health/ready");
  return response.ok ? (await response.text()) || "Healthy" : "Unavailable";
}

const links = [
  { to: "/approvals", label: "Approvals Inbox", permission: "workflow.task.read", hint: "Submit requests and act on approval tasks" },
  { to: "/workflow", label: "Workflow Definitions", permission: "workflow.definition.manage", hint: "Versioned approval flows and SLA rules" },
  { to: "/admin/users", label: "Users", permission: "iam.user.manage", hint: "Create users, assign roles, disable accounts" },
  { to: "/admin/roles", label: "Roles & Permissions", permission: "iam.role.manage", hint: "Role catalogue and permission matrix" },
  { to: "/admin/sessions", label: "Sessions Monitor", permission: "iam.session.read", hint: "Active sessions and force logout" },
  { to: "/audit", label: "Audit Explorer", permission: "audit.read", hint: "Hash-chained audit trail and verification" },
];

export function HomePage() {
  const { user, hasPermission, mfaEnrollmentRequired } = useAuth();
  const readiness = useQuery({ queryKey: ["health", "ready"], queryFn: fetchReadiness, refetchInterval: 15_000 });
  const visible = links.filter((link) => hasPermission(link.permission));

  return (
    <div className="space-y-5">
      <PageHeader title={`Welcome, ${user?.name ?? "user"}`} subtitle="Phase 1 — Identity, Workflow & Audit" />
      <div className="grid gap-4 md:grid-cols-3">
        <Card title="Signed in as">
          <p className="text-sm text-ink-2">{user?.email}</p>
          <div className="mt-2 flex flex-wrap gap-1.5">
            {user?.roles.map((role) => (
              <Badge key={role} tone="good">
                {role}
              </Badge>
            ))}
          </div>
        </Card>
        <Card title="Permissions">
          <p className="text-3xl font-semibold">{user?.permissions.length ?? 0}</p>
          <p className="mt-1 text-xs text-muted">Permission keys in your access token</p>
        </Card>
        <Card title="Security">
          {mfaEnrollmentRequired ? <Badge tone="warn">Authenticator setup required</Badge> : <Badge tone="good">MFA policy satisfied</Badge>}
          <p className="mt-2 font-mono text-xs text-muted">API readiness: {readiness.data ?? "checking…"}</p>
        </Card>
      </div>
      <div className="grid gap-4 md:grid-cols-2">
        {visible.map((link) => (
          <Link key={link.to} to={link.to} className="rounded-xl border border-line bg-card p-5 transition hover:border-teal">
            <div className="text-sm font-semibold">{link.label}</div>
            <div className="mt-1 text-sm text-ink-2">{link.hint}</div>
          </Link>
        ))}
      </div>
    </div>
  );
}
