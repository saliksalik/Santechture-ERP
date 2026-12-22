import { Boxes, Eye, EyeOff, Lock, Mail, ShieldCheck } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Navigate } from "react-router";

import { LoginVisual } from "../components/LoginVisual";
import { MfaDialog } from "../components/MfaDialog";
import { ThemeToggle } from "../components/ThemeToggle";
import { Button, ErrorText } from "../components/ui";
import { ApiError, errorMessage } from "../lib/api/client";
import { useAuth, type MfaChallenge } from "../lib/auth/AuthContext";

const inputBase =
  "w-full rounded-xl border border-line bg-paper/70 py-2.5 text-sm text-ink shadow-[0_1px_2px_rgba(16,24,40,0.03)] outline-none transition placeholder:text-muted focus:border-teal focus:bg-card focus:ring-2 focus:ring-teal/15";

export function LoginPage() {
  const { user, login, verifyMfa } = useAuth();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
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
    <div className="relative flex min-h-screen items-center justify-center overflow-hidden bg-paper p-4 sm:p-6">
      <div aria-hidden="true" className="pointer-events-none absolute inset-0 overflow-hidden">
        <div className="absolute -left-32 -top-32 h-96 w-96 rounded-full bg-teal/10 blur-3xl" />
        <div className="absolute -bottom-32 -right-32 h-96 w-96 rounded-full bg-indigo-500/10 blur-3xl" />
      </div>

      <div className="absolute right-4 top-4 z-20">
        <ThemeToggle />
      </div>

      <div className="login-fade-up relative grid w-full max-w-5xl overflow-hidden rounded-3xl border border-line bg-card shadow-[0_24px_70px_-32px_rgba(15,23,42,0.4)] lg:grid-cols-[1fr_1.08fr]">
        <div className="flex flex-col justify-center p-8 sm:p-10 lg:p-12">
          <div className="mx-auto w-full max-w-sm">
            <div className="mb-8 flex flex-col items-center text-center">
              <span className="grid h-16 w-16 place-items-center rounded-full border border-teal/15 bg-teal-soft text-teal shadow-[0_8px_24px_-12px_rgba(26,102,214,0.55)]">
                <Boxes size={30} aria-hidden="true" className="login-spin" />
              </span>
              <div className="mt-3 text-xl font-bold tracking-tight text-ink">Santechture</div>
              <div className="mt-0.5 text-[10px] font-semibold uppercase tracking-[0.2em] text-muted">ERP Suite</div>
            </div>

            <h1 className="text-center text-2xl font-bold tracking-tight text-ink">Sign in</h1>
            <p className="mt-1.5 mb-7 text-center text-sm text-ink-2">Welcome back. Enter your credentials to continue.</p>

            <form className="space-y-4" onSubmit={handleSubmit}>
              <div className="text-sm">
                <label htmlFor="login-email" className="mb-1.5 block font-medium text-ink-2">
                  Email
                </label>
                <div className="relative">
                  <Mail
                    size={16}
                    aria-hidden="true"
                    className="pointer-events-none absolute left-3.5 top-1/2 -translate-y-1/2 text-muted"
                  />
                  <input
                    id="login-email"
                    name="email"
                    type="email"
                    required
                    autoComplete="username"
                    placeholder="you@santechture.local"
                    value={email}
                    onChange={(event) => setEmail(event.target.value)}
                    className={`${inputBase} pl-10 pr-3`}
                  />
                </div>
              </div>
              <div className="text-sm">
                <label htmlFor="login-password" className="mb-1.5 block font-medium text-ink-2">
                  Password
                </label>
                <div className="relative">
                  <Lock
                    size={16}
                    aria-hidden="true"
                    className="pointer-events-none absolute left-3.5 top-1/2 -translate-y-1/2 text-muted"
                  />
                  <input
                    id="login-password"
                    name="password"
                    type={showPassword ? "text" : "password"}
                    required
                    autoComplete="current-password"
                    placeholder="Enter your password"
                    value={password}
                    onChange={(event) => setPassword(event.target.value)}
                    className={`${inputBase} pl-10 pr-11`}
                  />
                  <button
                    type="button"
                    onClick={() => setShowPassword((visible) => !visible)}
                    aria-label={showPassword ? "Hide password" : "Show password"}
                    title={showPassword ? "Hide password" : "Show password"}
                    className="absolute right-2 top-1/2 grid h-8 w-8 -translate-y-1/2 place-items-center rounded-lg text-muted transition hover:bg-teal-soft hover:text-teal focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40"
                  >
                    {showPassword ? <EyeOff size={16} aria-hidden="true" /> : <Eye size={16} aria-hidden="true" />}
                  </button>
                </div>
              </div>
              <ErrorText message={error} />
              <Button type="submit" className="w-full" disabled={busy}>
                {busy ? "Signing in…" : "Sign in"}
              </Button>
            </form>

            <div className="mt-7 flex items-start gap-2.5 border-t border-line pt-5 text-xs leading-relaxed text-muted">
              <ShieldCheck size={15} aria-hidden="true" className="mt-0.5 shrink-0 text-teal" />
              <p>Protected by MFA and step-up verification. Contact an administrator if you need access.</p>
            </div>
          </div>
        </div>

        <LoginVisual />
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
