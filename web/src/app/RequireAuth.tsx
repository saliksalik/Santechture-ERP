import { Navigate, Outlet } from "react-router";

import { useAuth } from "../lib/auth/AuthContext";

export function RequireAuth() {
  const { user, initializing } = useAuth();
  if (initializing) {
    return <div className="flex min-h-screen items-center justify-center text-sm text-muted">Checking session…</div>;
  }
  return user ? <Outlet /> : <Navigate to="/login" replace />;
}
