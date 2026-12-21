import { useEffect, useState } from "react";

import { api, errorMessage, unwrap } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { Button, ErrorText, Modal, SuccessText, TextInput } from "./ui";

export function ChangePasswordDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { completePasswordChange } = useAuth();
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      setCurrentPassword("");
      setNewPassword("");
      setError(null);
      setSuccess(null);
    }
  }, [open]);

  async function submit() {
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      await unwrap(api.POST("/api/v1/auth/change-password", { body: { currentPassword, newPassword } }));
      completePasswordChange();
      setCurrentPassword("");
      setNewPassword("");
      setSuccess("Password changed.");
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open={open}
      title="Change password"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={busy}>
            Close
          </Button>
          <Button onClick={() => void submit()} disabled={busy || !currentPassword || !newPassword}>
            {busy ? "Saving…" : "Change password"}
          </Button>
        </>
      }
    >
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Current password</span>
        <TextInput
          type="password"
          value={currentPassword}
          onChange={(event) => setCurrentPassword(event.target.value)}
          autoComplete="current-password"
        />
      </label>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">New password</span>
        <TextInput
          type="password"
          value={newPassword}
          onChange={(event) => setNewPassword(event.target.value)}
          autoComplete="new-password"
        />
      </label>
      <p className="text-xs text-muted">
        At least 12 characters with upper, lower, digit and symbol. Recent passwords cannot be reused.
      </p>
      <ErrorText message={error} />
      <SuccessText message={success} />
    </Modal>
  );
}
