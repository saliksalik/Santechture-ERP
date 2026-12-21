import { createBrowserRouter } from "react-router";

import { ApprovalsPage } from "../pages/ApprovalsPage";
import { AuditPage } from "../pages/AuditPage";
import { HomePage } from "../pages/HomePage";
import { LoginPage } from "../pages/LoginPage";
import { RolesPage } from "../pages/RolesPage";
import { SessionsPage } from "../pages/SessionsPage";
import { UsersPage } from "../pages/UsersPage";
import { WorkflowPage } from "../pages/WorkflowPage";
import { AppShell } from "./AppShell";
import { RequireAuth } from "./RequireAuth";

export const router = createBrowserRouter([
  { path: "/login", element: <LoginPage /> },
  {
    path: "/",
    element: <RequireAuth />,
    children: [
      {
        element: <AppShell />,
        children: [
          { index: true, element: <HomePage /> },
          { path: "approvals", element: <ApprovalsPage /> },
          { path: "workflow", element: <WorkflowPage /> },
          { path: "admin/users", element: <UsersPage /> },
          { path: "admin/roles", element: <RolesPage /> },
          { path: "admin/sessions", element: <SessionsPage /> },
          { path: "audit", element: <AuditPage /> },
        ],
      },
    ],
  },
]);
