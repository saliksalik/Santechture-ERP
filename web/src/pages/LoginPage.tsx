import { useState, type FormEvent } from "react";
import { Navigate } from "react-router";

import { MfaDialog } from "../components/MfaDialog";
import { Button, ErrorText, TextInput } from "../components/ui";
import { ApiError, errorMessage } from "../lib/api/client";
import { useAuth, type MfaChallenge } from "../lib/auth/AuthContext";

export function LoginPage() {
  const { user, login, verifyMfa } = useAuth();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [challenge, setChallenge] = useState<MfaChallenge | null>(null);
  const [mfaBusy, setMfaBusy] = useState(false);
  const [mfaError, setMfaError] = useState<string | null>(null);

  if (user) {
    return <Navigate to="/" replace />;
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const outcome = await login(email.trim(), password);
      if (outcome.status === "mfa") {
        setChallenge(outcome.challenge);
        setMfaError(null);
        setPassword("");
      }
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  async function handleMfa(code: string) {
    if (!challenge) {
      return;
    }
    setMfaBusy(true);
    setMfaError(null);
    try {
      await verifyMfa(challenge.challengeToken, code);
      setChallenge(null);
    } catch (caught) {
      if (caught instanceof ApiError && caught.code === "AUTH_MFA_INVALID" && typeof caught.details.attemptsRemaining === "number") {
        const remaining = caught.details.attemptsRemaining;
        setMfaError(`Invalid code. ${remaining} attempt${remaining === 1 ? "" : "s"} remaining.`);
      } else {
        setChallenge(null);
        setError(errorMessage(caught));
      }
    } finally {
      setMfaBusy(false);
    }
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-paper px-4">
      <div className="w-full max-w-sm rounded-2xl border border-line bg-card p-8 shadow-[0_10px_30px_-18px_rgba(15,23,42,0.25)]">
        <div className="mb-1 font-mono text-[11px] uppercase tracking-[0.2em] text-teal">Santechture ERP</div>
        <h1 className="mb-6 text-2xl font-semibold">Sign in</h1>
        <form className="space-y-4" onSubmit={handleSubmit}>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Email</span>
            <TextInput
              name="email"
              type="email"
              required
              autoComplete="username"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
            />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Password</span>
            <TextInput
              name="password"
              type="password"
              required
              autoComplete="current-password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
          </label>
          <ErrorText message={error} />
          <Button type="submit" className="w-full" disabled={busy}>
            {busy ? "Signing in…" : "Sign in"}
          </Button>
        </form>
      </div>
      <MfaDialog
        open={Boolean(challenge)}
        title="Two-factor verification"
        description={challenge ? `Enter the 6-digit code from your authenticator app for ${challenge.email}. Codes expire after 5 minutes.` : undefined}
        submitting={mfaBusy}
        error={mfaError}
        onSubmit={handleMfa}
      />
    </div>
  );
}
