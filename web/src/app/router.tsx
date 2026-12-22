import { lazy, Suspense, type ReactNode } from "react";
import { createBrowserRouter } from "react-router";

import { LoginPage } from "../pages/LoginPage";
import { AppShell } from "./AppShell";
import { RequireAuth } from "./RequireAuth";

const HomePage = lazy(() => import("../pages/HomePage").then((module) => ({ default: module.HomePage })));
const ApprovalsPage = lazy(() => import("../pages/ApprovalsPage").then((module) => ({ default: module.ApprovalsPage })));
const WorkflowPage = lazy(() => import("../pages/WorkflowPage").then((module) => ({ default: module.WorkflowPage })));
const UsersPage = lazy(() => import("../pages/UsersPage").then((module) => ({ default: module.UsersPage })));
const RolesPage = lazy(() => import("../pages/RolesPage").then((module) => ({ default: module.RolesPage })));
const SessionsPage = lazy(() => import("../pages/SessionsPage").then((module) => ({ default: module.SessionsPage })));
const AuditPage = lazy(() => import("../pages/AuditPage").then((module) => ({ default: module.AuditPage })));

function PageFallback() {
  return <div className="flex min-h-[40vh] items-center justify-center text-sm text-muted">Loading…</div>;
}

function page(element: ReactNode) {
  return <Suspense fallback={<PageFallback />}>{element}</Suspense>;
}

export const router = createBrowserRouter([
  { path: "/login", element: <LoginPage /> },
  {
    path: "/",
    element: <RequireAuth />,
    children: [
      {
        element: <AppShell />,
        children: [
          { index: true, element: page(<HomePage />) },
          { path: "approvals", element: page(<ApprovalsPage />) },
          { path: "workflow", element: page(<WorkflowPage />) },
          { path: "admin/users", element: page(<UsersPage />) },
          { path: "admin/roles", element: page(<RolesPage />) },
          { path: "admin/sessions", element: page(<SessionsPage />) },
          { path: "audit", element: page(<AuditPage />) },
        ],
      },
    ],
  },
]);
