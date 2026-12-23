import { useEffect, useState } from "react";

import { isValidMfaCodeInput } from "../lib/mfa";
import { Button, CodeInput, ErrorText, Modal } from "./ui";

type MfaDialogProps = {
  open: boolean;
  title?: string;
  description?: string;
  submitting?: boolean;
  error?: string | null;
  onSubmit: (code: string) => void | Promise<void>;
  onCancel?: () => void;
};

export function MfaDialog({
  open,
  title = "Authenticator code",
  description,
  submitting = false,
  error = null,
  onSubmit,
  onCancel,
}: MfaDialogProps) {
  const [code, setCode] = useState("");
  useEffect(() => {
    if (open) {
      setCode("");
    }
  }, [open]);

  const canSubmit = isValidMfaCodeInput(code) && !submitting;

  return (
    <Modal
      open={open}
      title={title}
      onClose={() => onCancel?.()}
      footer={
        <>
          {onCancel && (
            <Button variant="secondary" onClick={onCancel} disabled={submitting}>
              Cancel
            </Button>
          )}
          <Button type="submit" form="mfa-dialog-form" disabled={!canSubmit}>
            {submitting ? "Verifying…" : "Verify"}
          </Button>
        </>
      }
    >
      {description && <p className="text-sm text-ink-2">{description}</p>}
      <form
        id="mfa-dialog-form"
        className="space-y-3"
        onSubmit={(event) => {
          event.preventDefault();
          if (canSubmit) {
            void onSubmit(code.trim());
          }
        }}
      >
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">6-digit code or recovery code</span>
          <CodeInput autoFocus value={code} onChange={(event) => setCode(event.target.value)} />
        </label>
        <ErrorText message={error} />
      </form>
    </Modal>
  );
}
