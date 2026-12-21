import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { MfaDialog } from "../components/MfaDialog";
import { NoAccess, PermissionGate } from "../components/PermissionGate";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, SuccessText, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type RoleResponse, type UserResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { useStepUp } from "../lib/auth/stepUp";
import { formatDateTime } from "../lib/format";

export function UsersPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("iam.user.manage")) {
    return <NoAccess permission="iam.user.manage" />;
  }
  return <UsersContent />;
}

function UsersContent() {
  const { hasPermission } = useAuth();
  const canListRoles = hasPermission("iam.role.manage");
  const queryClient = useQueryClient();
  const stepUp = useStepUp();
  const [email, setEmail] = useState("");
  const [fullName, setFullName] = useState("");
  const [password, setPassword] = useState("");
  const [newUserRoles, setNewUserRoles] = useState<string[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [editingUser, setEditingUser] = useState<UserResponse | null>(null);
  const [editRoles, setEditRoles] = useState<string[]>([]);
  const [editBusy, setEditBusy] = useState(false);
  const [editError, setEditError] = useState<string | null>(null);

  const users = useQuery({
    queryKey: ["users"],
    queryFn: () => unwrap<UserResponse[]>(api.GET("/api/v1/users")),
  });

  const roles = useQuery({
    queryKey: ["roles"],
    enabled: canListRoles,
    queryFn: () => unwrap<RoleResponse[]>(api.GET("/api/v1/roles")),
  });

  const roleNames = roles.data?.map((role) => role.name) ?? [];

  function toggle(list: string[], value: string) {
    return list.includes(value) ? list.filter((item) => item !== value) : [...list, value];
  }

  async function createUser() {
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const user = await unwrap<UserResponse>(
        api.POST("/api/v1/users", {
          body: {
            email: email.trim(),
            fullName: fullName.trim(),
            password,
            roles: newUserRoles.length > 0 ? newUserRoles : null,
          },
        }),
      );
      setSuccess(`User ${user.email} created. They must change the password at first sign-in.`);
      setEmail("");
      setFullName("");
      setPassword("");
      setNewUserRoles([]);
      void queryClient.invalidateQueries({ queryKey: ["users"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  function openEditRoles(user: UserResponse) {
    setEditingUser(user);
    setEditRoles(user.roles);
    setEditError(null);
  }

  async function saveRoles() {
    if (!editingUser) {
      return;
    }
    setEditBusy(true);
    setEditError(null);
    try {
      await stepUp.run(() =>
        unwrap(
          api.POST("/api/v1/users/{id}/roles", {
            params: { path: { id: editingUser.id } },
            body: { roles: editRoles },
          }),
        ),
      );
      setEditingUser(null);
      void queryClient.invalidateQueries({ queryKey: ["users"] });
    } catch (caught) {
      setEditError(errorMessage(caught));
    } finally {
      setEditBusy(false);
    }
  }

  async function toggleActive(user: UserResponse) {
    setActionError(null);
    try {
      await stepUp.run(() =>
        unwrap(
          api.PATCH("/api/v1/users/{id}", {
            params: { path: { id: user.id } },
            body: { fullName: null, isActive: !user.isActive },
          }),
        ),
      );
      void queryClient.invalidateQueries({ queryKey: ["users"] });
    } catch (caught) {
      setActionError(errorMessage(caught));
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader title="Users" subtitle="Create accounts, assign roles and disable users" />
      <div className="grid gap-5 lg:grid-cols-[340px_1fr]">
        <Card title="New user">
          <div className="space-y-3">
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Email</span>
              <TextInput
                type="email"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                placeholder="user@santechture.local"
              />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Full name</span>
              <TextInput value={fullName} onChange={(event) => setFullName(event.target.value)} placeholder="Full name" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Initial password</span>
              <TextInput
                type="password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                autoComplete="new-password"
              />
            </label>
            <p className="text-xs text-muted">
              Minimum 12 characters with upper, lower, digit and symbol. The user must change it at first sign-in.
            </p>
            <div>
              <div className="mb-1 text-sm text-ink-2">Roles</div>
              {canListRoles ? (
                roles.isLoading ? (
                  <LoadingText />
                ) : (
                  <div className="max-h-40 space-y-1 overflow-y-auto rounded-md border border-line bg-paper p-2">
                    {roleNames.map((name) => (
                      <label key={name} className="flex items-center gap-2 text-xs">
                        <input
                          type="checkbox"
                          checked={newUserRoles.includes(name)}
                          onChange={() => setNewUserRoles((current) => toggle(current, name))}
                        />
                        <span>{name}</span>
                      </label>
                    ))}
                  </div>
                )
              ) : (
                <p className="text-xs text-muted">Role list requires iam.role.manage; roles can be assigned later.</p>
              )}
            </div>
            <ErrorText message={error} />
            <SuccessText message={success} />
            <Button onClick={() => void createUser()} disabled={busy || !email.trim() || !fullName.trim() || !password}>
              {busy ? "Creating…" : "Create user"}
            </Button>
          </div>
        </Card>
        <Card title={`Users (${users.data?.length ?? 0})`}>
          <div className="space-y-3">
            <ErrorText message={actionError} />
            {users.isLoading && <LoadingText />}
            {users.isError && <ErrorText message={errorMessage(users.error)} />}
            <div className="overflow-x-auto">
              <table className="w-full text-left text-sm">
                <thead className="text-xs text-muted">
                  <tr>
                    <th className="py-1.5 pr-3">User</th>
                    <th className="py-1.5 pr-3">Status</th>
                    <th className="py-1.5 pr-3">Roles</th>
                    <th className="py-1.5 pr-3">MFA</th>
                    <th className="py-1.5">Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {users.data?.map((user) => (
                    <tr key={user.id} className="border-t border-line align-top">
                      <td className="py-2 pr-3">
                        <div className="font-medium">{user.fullName}</div>
                        <div className="text-xs text-muted">{user.email}</div>
                        <div className="text-[11px] text-muted">Created {formatDateTime(user.createdAt)}</div>
                      </td>
                      <td className="py-2 pr-3">
                        <div className="flex flex-wrap gap-1">
                          {user.isActive ? <Badge tone="good">Active</Badge> : <Badge tone="bad">Disabled</Badge>}
                          {user.mustChangePassword && <Badge tone="warn">Password change</Badge>}
                        </div>
                      </td>
                      <td className="py-2 pr-3">
                        <div className="flex flex-wrap gap-1">
                          {user.roles.length > 0 ? user.roles.map((role) => <Badge key={role}>{role}</Badge>) : <span className="text-xs text-muted">—</span>}
                        </div>
                      </td>
                      <td className="py-2 pr-3">
                        {user.mfaEnabled ? <Badge tone="good">On</Badge> : <Badge>Off</Badge>}
                      </td>
                      <td className="py-2">
                        <div className="flex flex-wrap gap-2">
                          <PermissionGate permission="iam.user.manage">
                            <Button variant="secondary" onClick={() => openEditRoles(user)}>
                              Edit roles
                            </Button>
                            <Button variant={user.isActive ? "danger" : "secondary"} onClick={() => void toggleActive(user)}>
                              {user.isActive ? "Disable" : "Enable"}
                            </Button>
                          </PermissionGate>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </Card>
      </div>

      <Modal
        open={Boolean(editingUser)}
        title={editingUser ? `Roles for ${editingUser.email}` : "Roles"}
        onClose={() => setEditingUser(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setEditingUser(null)} disabled={editBusy}>
              Cancel
            </Button>
            <Button onClick={() => void saveRoles()} disabled={editBusy}>
              {editBusy ? "Saving…" : "Save roles"}
            </Button>
          </>
        }
      >
        {canListRoles ? (
          roles.data ? (
            <div className="max-h-72 space-y-1 overflow-y-auto rounded-md border border-line bg-paper p-3">
              {roles.data.map((role) => (
                <label key={role.id} className="flex items-start gap-2 text-sm">
                  <input
                    type="checkbox"
                    className="mt-1"
                    checked={editRoles.includes(role.name)}
                    onChange={() => setEditRoles((current) => toggle(current, role.name))}
                  />
                  <span>
                    <span className="font-medium">{role.name}</span>
                    <span className="block font-mono text-[11px] text-muted">{role.permissions.join(", ")}</span>
                  </span>
                </label>
              ))}
            </div>
          ) : (
            <LoadingText />
          )
        ) : (
          <p className="text-sm text-muted">Role list requires iam.role.manage.</p>
        )}
        <p className="text-xs text-muted">Conflicting duty combinations are rejected with DUTY_CONFLICT.</p>
        <ErrorText message={editError} />
      </Modal>

      <MfaDialog
        open={stepUp.dialog.open}
        title="Confirm with authenticator"
        description="Enter your current 6-digit code to continue."
        submitting={stepUp.dialog.submitting}
        error={stepUp.dialog.error}
        onSubmit={stepUp.dialog.submit}
        onCancel={stepUp.dialog.cancel}
      />
    </div>
  );
}
