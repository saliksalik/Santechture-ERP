import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { MfaDialog } from "../components/MfaDialog";
import { NoAccess } from "../components/PermissionGate";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, SuccessText, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type PermissionResponse, type RoleResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { useStepUp } from "../lib/auth/stepUp";

export function RolesPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("iam.role.manage")) {
    return <NoAccess permission="iam.role.manage" />;
  }
  return <RolesContent />;
}

function PermissionChecks({
  permissions,
  selected,
  onToggle,
}: {
  permissions: PermissionResponse[];
  selected: string[];
  onToggle: (key: string) => void;
}) {
  return (
    <div className="max-h-64 space-y-1 overflow-y-auto rounded-md border border-line bg-paper p-2">
      {permissions.map((permission) => (
        <label key={permission.key} className="flex items-start gap-2 rounded px-1 py-0.5 text-xs hover:bg-card">
          <input type="checkbox" className="mt-0.5" checked={selected.includes(permission.key)} onChange={() => onToggle(permission.key)} />
          <span>
            <span className="font-mono text-ink">{permission.key}</span>
            {permission.description && <span className="block text-muted">{permission.description}</span>}
          </span>
        </label>
      ))}
    </div>
  );
}

function RolesContent() {
  const queryClient = useQueryClient();
  const stepUp = useStepUp();
  const [selectedRoleId, setSelectedRoleId] = useState<string | null>(null);
  const [draftPermissions, setDraftPermissions] = useState<string[] | null>(null);
  const [saveBusy, setSaveBusy] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saveSuccess, setSaveSuccess] = useState<string | null>(null);
  const [newName, setNewName] = useState("");
  const [newDescription, setNewDescription] = useState("");
  const [newPermissions, setNewPermissions] = useState<string[]>([]);
  const [createBusy, setCreateBusy] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);
  const [createSuccess, setCreateSuccess] = useState<string | null>(null);

  const roles = useQuery({
    queryKey: ["roles"],
    queryFn: () => unwrap<RoleResponse[]>(api.GET("/api/v1/roles")),
  });
  const permissions = useQuery({
    queryKey: ["permissions"],
    queryFn: () => unwrap<PermissionResponse[]>(api.GET("/api/v1/permissions")),
  });

  const selectedRole = roles.data?.find((role) => role.id === selectedRoleId) ?? roles.data?.[0] ?? null;
  const effectivePermissions = draftPermissions ?? selectedRole?.permissions ?? [];

  function toggle(list: string[], key: string) {
    return list.includes(key) ? list.filter((item) => item !== key) : [...list, key];
  }

  function selectRole(roleId: string) {
    setSelectedRoleId(roleId);
    setDraftPermissions(null);
    setSaveError(null);
    setSaveSuccess(null);
  }

  async function savePermissions() {
    if (!selectedRole) {
      return;
    }
    setSaveBusy(true);
    setSaveError(null);
    setSaveSuccess(null);
    try {
      const updated = await stepUp.run(() =>
        unwrap<RoleResponse>(
          api.PUT("/api/v1/roles/{id}/permissions", {
            params: { path: { id: selectedRole.id } },
            body: { permissions: effectivePermissions },
          }),
        ),
      );
      setSaveSuccess(`Saved ${updated.permissions.length} permission(s) on ${updated.name}.`);
      setDraftPermissions(null);
      void queryClient.invalidateQueries({ queryKey: ["roles"] });
    } catch (caught) {
      setSaveError(errorMessage(caught));
    } finally {
      setSaveBusy(false);
    }
  }

  async function createRole() {
    setCreateBusy(true);
    setCreateError(null);
    setCreateSuccess(null);
    try {
      const created = await stepUp.run(() =>
        unwrap<RoleResponse>(
          api.POST("/api/v1/roles", {
            body: {
              name: newName.trim(),
              description: newDescription.trim() || null,
              permissions: newPermissions,
            },
          }),
        ),
      );
      setCreateSuccess(`Role ${created.name} created with ${created.permissions.length} permission(s).`);
      setNewName("");
      setNewDescription("");
      setNewPermissions([]);
      setSelectedRoleId(created.id);
      setDraftPermissions(null);
      void queryClient.invalidateQueries({ queryKey: ["roles"] });
    } catch (caught) {
      setCreateError(errorMessage(caught));
    } finally {
      setCreateBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader title="Roles & Permissions" subtitle="Role catalogue and permission matrix with separation-of-duties checks" />
      <div className="grid gap-5 lg:grid-cols-[360px_1fr]">
        <Card title="New role">
          <div className="space-y-3">
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Role name</span>
              <TextInput value={newName} onChange={(event) => setNewName(event.target.value)} placeholder="e.g. Finance Approver" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Description</span>
              <TextInput value={newDescription} onChange={(event) => setNewDescription(event.target.value)} />
            </label>
            <div>
              <div className="mb-1 text-sm text-ink-2">Permissions</div>
              {permissions.data ? (
                <PermissionChecks
                  permissions={permissions.data}
                  selected={newPermissions}
                  onToggle={(key) => setNewPermissions((current) => toggle(current, key))}
                />
              ) : (
                <LoadingText />
              )}
            </div>
            <ErrorText message={createError} />
            <SuccessText message={createSuccess} />
            <Button onClick={() => void createRole()} disabled={createBusy || !newName.trim()}>
              {createBusy ? "Creating…" : "Create role"}
            </Button>
          </div>
        </Card>
        <div className="space-y-4">
          <Card title="Roles">
            {roles.isLoading && <LoadingText />}
            {roles.isError && <ErrorText message={errorMessage(roles.error)} />}
            <div className="flex flex-wrap gap-2">
              {roles.data?.map((role) => (
                <button
                  key={role.id}
                  type="button"
                  onClick={() => selectRole(role.id)}
                  className={`rounded-md border px-3 py-1.5 text-left text-xs transition ${
                    selectedRole?.id === role.id ? "border-teal bg-teal-soft text-teal-2" : "border-line bg-paper text-ink hover:border-teal"
                  }`}
                >
                  <span className="block font-medium">{role.name}</span>
                  <span className="font-mono text-[11px] text-muted">{role.permissions.length} permissions</span>
                </button>
              ))}
            </div>
          </Card>
          <Card title={selectedRole ? `Permission matrix — ${selectedRole.name}` : "Permission matrix"}>
            {!selectedRole ? (
              <p className="text-sm text-muted">Select a role to view its permissions.</p>
            ) : permissions.data ? (
              <div className="space-y-3">
                {draftPermissions !== null && <Badge tone="warn">Unsaved changes</Badge>}
                <div className="overflow-x-auto">
                  <table className="w-full text-left text-xs">
                    <thead className="text-muted">
                      <tr>
                        <th className="w-10 py-1.5 pr-3">Allow</th>
                        <th className="py-1.5 pr-3">Permission key</th>
                        <th className="py-1.5">Description</th>
                      </tr>
                    </thead>
                    <tbody>
                      {permissions.data.map((permission) => (
                        <tr key={permission.key} className="border-t border-line">
                          <td className="py-1.5 pr-3">
                            <input
                              type="checkbox"
                              aria-label={permission.key}
                              checked={effectivePermissions.includes(permission.key)}
                              onChange={() => setDraftPermissions(toggle(effectivePermissions, permission.key))}
                            />
                          </td>
                          <td className="py-1.5 pr-3 font-mono">{permission.key}</td>
                          <td className="py-1.5 text-muted">{permission.description ?? "—"}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <p className="text-xs text-muted">
                  Editing roles requires a fresh authenticator code. Permission changes apply on the user's next sign-in or token refresh.
                </p>
                <ErrorText message={saveError} />
                <SuccessText message={saveSuccess} />
                <Button onClick={() => void savePermissions()} disabled={saveBusy || draftPermissions === null}>
                  {saveBusy ? "Saving…" : "Save permissions"}
                </Button>
              </div>
            ) : (
              <LoadingText />
            )}
          </Card>
        </div>
      </div>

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
