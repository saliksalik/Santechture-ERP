import { QRCodeSVG } from "qrcode.react";
import { useEffect, useState } from "react";

import { api, errorMessage, unwrap, type Schemas } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { Button, ErrorText, Modal, SuccessText } from "./ui";

type Enrollment = Schemas["MfaEnrollResponse"];

export function MfaEnrollDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { completeMfaEnrollment } = useAuth();
  const [enrollment, setEnrollment] = useState<Enrollment | null>(null);
  const [code, setCode] = useState("");
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!open) {
      setEnrollment(null);
      setCode("");
      setRecoveryCodes(null);
      setError(null);
      setBusy(false);
      return;
    }

    let cancelled = false;
    setBusy(true);
    setError(null);
    void (async () => {
      try {
        const result = await unwrap<Enrollment>(api.POST("/api/v1/auth/mfa/enroll", {}));
        if (!cancelled) {
          setEnrollment(result);
        }
      } catch (caught) {
        if (!cancelled) {
          setError(errorMessage(caught));
        }
      } finally {
        if (!cancelled) {
          setBusy(false);
        }
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [open]);

  async function confirm() {
    setBusy(true);
    setError(null);
    try {
      const result = await unwrap<Schemas["MfaConfirmResponse"]>(
        api.POST("/api/v1/auth/mfa/confirm", { body: { code: code.trim() } }),
      );
      setRecoveryCodes(result.recoveryCodes);
      completeMfaEnrollment();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  function handleClose() {
    setEnrollment(null);
    setCode("");
    setRecoveryCodes(null);
    setError(null);
    onClose();
  }

  return (
    <Modal
      open={open}
      title={recoveryCodes ? "Save your recovery codes" : "Set up authenticator app"}
      onClose={handleClose}
      footer={
        recoveryCodes ? (
          <Button onClick={handleClose}>Done</Button>
        ) : (
          <>
            <Button variant="secondary" onClick={handleClose} disabled={busy}>
              Cancel
            </Button>
            <Button onClick={() => void confirm()} disabled={busy || code.trim().length < 6}>
              {busy ? "Working…" : "Confirm code"}
            </Button>
          </>
        )
      }
    >
      {recoveryCodes ? (
        <div className="space-y-3">
          <SuccessText message="Multi-factor authentication is enabled." />
          <p className="text-sm text-ink-2">
            Store these recovery codes somewhere safe. Each code can be used once if you lose access to your authenticator.
          </p>
          <div className="grid grid-cols-2 gap-2 rounded-md border border-line bg-paper p-3 font-mono text-sm" data-testid="recovery-codes">
            {recoveryCodes.map((recovery) => (
              <span key={recovery}>{recovery}</span>
            ))}
          </div>
        </div>
      ) : enrollment ? (
        <div className="space-y-3">
          <p className="text-sm text-ink-2">
            Scan this QR code with Google Authenticator or Microsoft Authenticator, then enter the 6-digit code it shows.
          </p>
          <div className="flex justify-center rounded-md border border-line bg-white p-4">
            <QRCodeSVG value={enrollment.provisioningUri} size={190} />
          </div>
          <p className="text-xs text-muted">
            Manual key: <span className="font-mono text-ink-2" data-testid="mfa-secret">{enrollment.secret}</span>
          </p>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Verification code</span>
            <input
              value={code}
              onChange={(event) => setCode(event.target.value)}
              inputMode="numeric"
              autoComplete="one-time-code"
              placeholder="123456"
              className="w-full rounded-md border border-line bg-paper px-3 py-2 font-mono text-lg tracking-[0.3em] outline-none focus:border-teal"
            />
          </label>
          <ErrorText message={error} />
        </div>
      ) : (
        <div className="space-y-2">
          <p className="text-sm text-muted">{busy ? "Preparing authenticator setup…" : "Authenticator setup"}</p>
          <ErrorText message={error} />
        </div>
      )}
    </Modal>
  );
}
