import { Boxes, Eye, EyeOff, Lock, Mail, ShieldCheck } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Navigate } from "react-router";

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

      <div className="login-fade-up relative grid w-full max-w-4xl overflow-hidden rounded-3xl border border-line bg-card shadow-[0_24px_70px_-32px_rgba(15,23,42,0.4)] lg:grid-cols-[1.05fr_1fr]">
        <div className="relative hidden flex-col items-center justify-center overflow-hidden bg-[linear-gradient(140deg,#061737_0%,#0b2a70_35%,#1043ad_70%,#195be0_100%)] p-9 text-white lg:flex">
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle_at_50%_42%,rgba(96,165,250,0.28)_0%,transparent_65%)]"
          />
          <div aria-hidden="true" className="login-grid pointer-events-none absolute inset-0" />

          <svg
            aria-hidden="true"
            viewBox="0 0 400 400"
            preserveAspectRatio="xMidYMid slice"
            className="pointer-events-none absolute inset-0 h-full w-full"
          >
            <defs>
              <linearGradient id="loginOrbitA" x1="0%" y1="0%" x2="100%" y2="100%">
                <stop offset="0%" stopColor="rgba(147,197,253,0.55)" />
                <stop offset="50%" stopColor="rgba(255,255,255,0.12)" />
                <stop offset="100%" stopColor="rgba(56,189,248,0.5)" />
              </linearGradient>
              <linearGradient id="loginOrbitB" x1="100%" y1="0%" x2="0%" y2="100%">
                <stop offset="0%" stopColor="rgba(255,255,255,0.32)" />
                <stop offset="100%" stopColor="rgba(147,197,253,0.04)" />
              </linearGradient>
            </defs>

            <circle
              className="login-radar"
              cx="200"
              cy="200"
              r="84"
              fill="none"
              stroke="rgba(191,219,254,0.4)"
              strokeWidth="1"
              style={{ transformOrigin: "200px 200px" }}
            />
            <circle
              className="login-radar login-radar-delayed"
              cx="200"
              cy="200"
              r="84"
              fill="none"
              stroke="rgba(125,211,252,0.35)"
              strokeWidth="1"
              style={{ transformOrigin: "200px 200px" }}
            />

            <g className="login-spin-reverse" style={{ transformOrigin: "200px 200px" }}>
              <circle
                cx="200"
                cy="200"
                r="164"
                fill="none"
                stroke="rgba(255,255,255,0.16)"
                strokeWidth="1"
                strokeDasharray="4 8"
              />
            </g>

            <circle cx="200" cy="200" r="126" fill="none" stroke="rgba(255,255,255,0.08)" strokeWidth="1" />

            <ellipse
              cx="200"
              cy="200"
              rx="146"
              ry="64"
              fill="none"
              stroke="url(#loginOrbitA)"
              strokeWidth="1.25"
              transform="rotate(-24 200 200)"
            />
            <ellipse
              className="login-dash"
              cx="200"
              cy="200"
              rx="128"
              ry="50"
              fill="none"
              stroke="url(#loginOrbitB)"
              strokeWidth="1"
              strokeDasharray="6 5"
              transform="rotate(28 200 200)"
            />

            <g className="login-orbit" style={{ transformOrigin: "200px 200px" }}>
              <circle cx="200" cy="36" r="3" fill="#e0f2fe" />
              <circle cx="200" cy="36" r="6" fill="none" stroke="rgba(186,230,253,0.5)" strokeWidth="1" />
            </g>
            <g className="login-orbit-fast" style={{ transformOrigin: "200px 200px" }}>
              <circle cx="200" cy="364" r="2.4" fill="#7dd3fc" />
            </g>

            <g fill="#e0f2fe">
              <circle className="login-twinkle" cx="62" cy="112" r="2" />
              <circle className="login-twinkle-delay" cx="336" cy="102" r="2.2" />
              <circle className="login-twinkle" cx="58" cy="292" r="1.8" />
              <circle className="login-twinkle-delay" cx="338" cy="268" r="2.1" />
              <circle className="login-twinkle" cx="110" cy="330" r="1.6" />
              <circle className="login-twinkle-delay" cx="296" cy="72" r="1.7" />
            </g>
          </svg>

          <div className="relative z-10 flex flex-col items-center gap-6 text-center">
            <div className="grid h-28 w-28 place-items-center rounded-full border border-white/25 bg-white/10 shadow-[0_8px_32px_rgba(2,12,40,0.35),inset_0_1px_0_rgba(255,255,255,0.3)] backdrop-blur-md transition-transform duration-500 hover:scale-105">
              <Boxes size={50} aria-hidden="true" className="login-spin text-white drop-shadow" />
            </div>
            <div className="text-3xl font-bold tracking-tight text-white drop-shadow-sm">Santechture</div>
          </div>
        </div>

        <div className="flex flex-col justify-center p-8 sm:p-10">
          <div className="mx-auto w-full max-w-sm">
            <div className="mb-1 flex items-center gap-2 font-mono text-[11px] uppercase tracking-[0.2em] text-teal lg:hidden">
              Santechture ERP
            </div>
            <h1 className="text-2xl font-bold tracking-tight text-ink">Sign in</h1>
            <p className="mt-1.5 mb-7 text-sm text-ink-2">Welcome back. Enter your credentials to continue.</p>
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
