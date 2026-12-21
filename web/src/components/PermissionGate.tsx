import type { ReactNode } from "react";

import { useAuth } from "../lib/auth/AuthContext";
import { Card } from "./ui";

export function PermissionGate({ permission, children, fallback = null }: { permission: string; children: ReactNode; fallback?: ReactNode }) {
  const { hasPermission } = useAuth();
  return <>{hasPermission(permission) ? children : fallback}</>;
}

export function NoAccess({ permission }: { permission: string }) {
  return (
    <Card>
      <h2 className="text-lg font-semibold">You do not have access to this screen</h2>
      <p className="mt-2 text-sm text-ink-2">
        This screen requires the <span className="font-mono text-xs text-ink">{permission}</span> permission. Ask an administrator if you need it.
      </p>
    </Card>
  );
}
