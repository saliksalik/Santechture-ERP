import { ArrowLeft, Check, Eye, EyeOff, KeyRound, Lock, Mail, ShieldCheck, UserRound } from "lucide-react";
import { useState, type FormEvent, type KeyboardEvent } from "react";
import { Navigate } from "react-router";

import { LoginVisual } from "../components/LoginVisual";
import { MfaDialog } from "../components/MfaDialog";
import { SerpLogo } from "../components/SerpLogo";
import { ThemePalettePicker } from "../components/ThemePalettePicker";
import { ThemeToggle } from "../components/ThemeToggle";
import { ApiError, errorMessage } from "../lib/api/client";
import { useAuth, type MfaChallenge } from "../lib/auth/AuthContext";

type LoginMode = "login" | "sso" | "reset";

const rememberedEmailKey = "serp.rememberedEmail";
const inputClass = "login-input h-11 w-full rounded-md text-sm transition";

const primaryButtonClass =
  "h-11 w-full rounded-md bg-teal text-xs font-bold uppercase tracking-[0.18em] text-white shadow-[0_14px_28px_-14px_color-mix(in_srgb,var(--color-teal)_90%,transparent)] transition hover:bg-teal-2 focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40 disabled:cursor-not-allowed disabled:opacity-70";

function readRememberedEmail(): string {
  try {
    return window.localStorage.getItem(rememberedEmailKey) ?? "";
  } catch {
    return "";
  }
}

export function LoginPage() {
  const { user, login, verifyMfa } = useAuth();
  const [mode, setMode] = useState<LoginMode>("login");
  const [email, setEmail] = useState(readRememberedEmail);
  const [remember, setRemember] = useState(() => readRememberedEmail().length > 0);
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [capsLock, setCapsLock] = useState(false);
  const [ssoId, setSsoId] = useState("");
  const [resetEmail, setResetEmail] = useState(readRememberedEmail);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [info, setInfo] = useState<string | null>(null);
  const [challenge, setChallenge] = useState<MfaChallenge | null>(null);
  const [mfaBusy, setMfaBusy] = useState(false);
  const [mfaError, setMfaError] = useState<string | null>(null);

  if (user) {
    return <Navigate to="/" replace />;
  }

  function persistRememberedEmail(value: string) {
    try {
      if (remember) {
        window.localStorage.setItem(rememberedEmailKey, value);
      } else {
        window.localStorage.removeItem(rememberedEmailKey);
      }
    } catch {
      // Storage may be unavailable in private mode; login still works.
    }
  }

  function switchMode(next: LoginMode) {
    setMode(next);
    setError(null);
    setInfo(null);
  }

  function handlePasswordKey(event: KeyboardEvent<HTMLInputElement>) {
    setCapsLock(event.getModifierState("CapsLock"));
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    setInfo(null);
    try {
      const outcome = await login(email.trim(), password);
      persistRememberedEmail(email.trim());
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

  function handleSsoSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setInfo("Single Sign-On is not configured for this SERP workspace yet. Use Login with your email address and password.");
  }

  function handleResetSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setInfo("Password resets are handled by your administrator. Contact your SERP admin or support to regain access.");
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

  const heading = mode === "login" ? "Login" : mode === "sso" ? "Single Sign On" : "Password Reset";

  return (
    <div className="login-page relative min-h-screen overflow-hidden p-0 lg:p-5">
      <div className="absolute right-4 top-4 z-40 flex items-center gap-2 sm:right-6 sm:top-6">
        <ThemePalettePicker className="inline-flex h-9 w-9 items-center justify-center rounded-md border border-line bg-card/90 text-ink-2 shadow-sm backdrop-blur transition hover:border-teal/40 hover:bg-teal-soft hover:text-teal focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40" />
        <ThemeToggle className="inline-flex h-9 w-9 items-center justify-center rounded-md border border-line bg-card/90 text-ink-2 shadow-sm backdrop-blur transition hover:border-teal/40 hover:bg-teal-soft hover:text-teal focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40" />
      </div>

      <div className="login-card relative mx-auto flex min-h-screen w-full max-w-[1440px] flex-col overflow-hidden md:flex-row lg:min-h-[calc(100vh-40px)] lg:rounded-md">
        <span aria-hidden="true" className="login-rail absolute inset-y-0 left-0 z-20 w-2.5" />

        <section className="relative flex min-h-screen w-full flex-col lg:min-h-[calc(100vh-40px)] lg:w-[46%] lg:shrink-0 lg:flex-row">
          <div className="login-brand-panel hidden w-[34%] shrink-0 flex-col items-center justify-center border-r px-5 xl:flex">
            <div className="login-fade-up flex flex-col items-center text-center">
              <SerpLogo size={92} />
              <div className="mt-4 text-[26px] font-bold tracking-[0.08em] text-ink">SERP</div>
              <div className="mt-5 h-px w-10 bg-line" />
              <p className="mt-4 max-w-[190px] text-[11px] leading-relaxed text-muted">Enterprise Resource Planning</p>
            </div>
          </div>

          <div className="login-form-panel flex w-full flex-1 flex-col justify-center px-6 py-14 sm:px-10 lg:px-10 xl:px-12">
            <div className="mb-8 flex flex-col items-center text-center md:hidden">
              <SerpLogo size={64} />
              <div className="mt-2 text-xl font-bold tracking-[0.08em] text-ink">SERP</div>
              <div className="mt-1 text-[10px] font-medium text-muted">Enterprise Resource Planning</div>
            </div>

            <div className="login-fade-up mx-auto w-full max-w-[350px]">
              <div className="mb-6 text-center">
                <h1 className="text-[20px] font-bold uppercase tracking-[0.16em] text-ink">{heading}</h1>
                {mode === "login" && (
                  <p className="mt-2 text-xs leading-relaxed text-muted">
                    Welcome back. Enter your credentials to access your SERP workspace.
                  </p>
                )}
              </div>

              {mode === "login" && (
                <form className="space-y-4" onSubmit={handleSubmit}>
                  <div>
                    <label htmlFor="login-email" className="mb-1.5 block text-xs font-semibold text-ink-2">
                      Email Address
                    </label>
                    <div className="relative">
                      <Mail size={16} aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted" />
                      <input
                        id="login-email"
                        name="email"
                        type="email"
                        required
                        autoComplete="username"
                        placeholder="you@company.com"
                        value={email}
                        onChange={(event) => setEmail(event.target.value)}
                        className={`${inputClass} pl-10 pr-3`}
                      />
                    </div>
                  </div>
                  <div>
                    <label htmlFor="login-password" className="mb-1.5 block text-xs font-semibold text-ink-2">
                      Password
                    </label>
                    <div className="relative">
                      <Lock size={16} aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted" />
                      <input
                        id="login-password"
                        name="password"
                        type={showPassword ? "text" : "password"}
                        required
                        autoComplete="current-password"
                        placeholder="Enter your password"
                        value={password}
                        onChange={(event) => setPassword(event.target.value)}
                        onKeyDown={handlePasswordKey}
                        onKeyUp={handlePasswordKey}
                        className={`${inputClass} pl-10 pr-[6.8rem]`}
                      />
                      <div className="absolute right-2 top-1/2 flex -translate-y-1/2 items-center gap-1">
                        {capsLock && (
                          <span className="rounded border border-warn/30 bg-warn-soft px-1.5 py-0.5 text-[10px] font-semibold text-warn">
                            Caps Lock
                          </span>
                        )}
                        <button
                          type="button"
                          onClick={() => setShowPassword((visible) => !visible)}
                          aria-label={showPassword ? "Hide password" : "Show password"}
                          title={showPassword ? "Hide password" : "Show password"}
                          className="grid h-8 w-8 place-items-center rounded-md text-muted transition hover:bg-teal-soft hover:text-teal focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40"
                        >
                          {showPassword ? <EyeOff size={15} aria-hidden="true" /> : <Eye size={15} aria-hidden="true" />}
                        </button>
                      </div>
                    </div>
                  </div>

                  <label className="flex cursor-pointer select-none items-center gap-2 text-xs text-ink-2">
                    <span className="relative grid h-4 w-4 place-items-center">
                      <input
                        type="checkbox"
                        checked={remember}
                        onChange={(event) => setRemember(event.target.checked)}
                        className="h-4 w-4 appearance-none rounded border border-line bg-card transition checked:border-teal checked:bg-teal"
                      />
                      {remember && <Check size={11} aria-hidden="true" strokeWidth={3} className="pointer-events-none absolute text-white" />}
                    </span>
                    Remember Me
                  </label>

                  {error && (
                    <p role="alert" className="rounded-md border border-danger/30 bg-danger/10 px-3 py-2 text-sm text-danger">
                      {error}
                    </p>
                  )}
                  {info && (
                    <p className="rounded-md border border-teal/25 bg-teal-soft px-3 py-2 text-xs leading-relaxed text-teal">{info}</p>
                  )}

                  <button type="submit" disabled={busy} className={primaryButtonClass}>
                    {busy ? "Signing in…" : "Sign in"}
                  </button>

                  <div className="flex items-center justify-between pt-1 text-xs">
                    <button
                      type="button"
                      onClick={() => switchMode("sso")}
                      className="font-semibold text-teal transition hover:text-teal-2"
                    >
                      Single Sign On
                    </button>
                    <button
                      type="button"
                      onClick={() => switchMode("reset")}
                      className="font-semibold text-teal transition hover:text-teal-2"
                    >
                      Forgot Password
                    </button>
                  </div>
                </form>
              )}

              {mode === "sso" && (
                <form className="space-y-4" onSubmit={handleSsoSubmit}>
                  <p className="text-xs leading-relaxed text-muted">
                    Sign in with your organization identity provider. Enter your Single Sign On Name ID to continue.
                  </p>
                  <div>
                    <label htmlFor="sso-name-id" className="mb-1.5 block text-xs font-semibold text-ink-2">
                      Single Sign On Name ID
                    </label>
                    <div className="relative">
                      <UserRound size={16} aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted" />
                      <input
                        id="sso-name-id"
                        name="sso-id"
                        type="text"
                        autoComplete="username"
                        placeholder="name@company.com"
                        value={ssoId}
                        onChange={(event) => setSsoId(event.target.value)}
                        className={`${inputClass} pl-10 pr-3`}
                      />
                    </div>
                  </div>

                  <label className="flex cursor-pointer select-none items-center gap-2 text-xs text-ink-2">
                    <span className="relative grid h-4 w-4 place-items-center">
                      <input
                        type="checkbox"
                        checked={remember}
                        onChange={(event) => setRemember(event.target.checked)}
                        className="h-4 w-4 appearance-none rounded border border-line bg-card transition checked:border-teal checked:bg-teal"
                      />
                      {remember && <Check size={11} aria-hidden="true" strokeWidth={3} className="pointer-events-none absolute text-white" />}
                    </span>
                    Remember Me
                  </label>

                  {info && (
                    <p className="rounded-md border border-teal/25 bg-teal-soft px-3 py-2 text-xs leading-relaxed text-teal">{info}</p>
                  )}

                  <button type="submit" className={primaryButtonClass}>
                    Continue
                  </button>

                  <div className="pt-1 text-xs">
                    <button
                      type="button"
                      onClick={() => switchMode("login")}
                      className="inline-flex items-center gap-1.5 font-semibold text-teal transition hover:text-teal-2"
                    >
                      <ArrowLeft size={13} aria-hidden="true" />
                      Not Single Sign On
                    </button>
                  </div>
                </form>
              )}

              {mode === "reset" && (
                <form className="space-y-4" onSubmit={handleResetSubmit}>
                  <p className="text-xs leading-relaxed text-muted">
                    Enter your account email address. SERP administrators issue password resets to keep this workspace secure.
                  </p>
                  <div>
                    <label htmlFor="reset-username" className="mb-1.5 block text-xs font-semibold text-ink-2">
                      Username
                    </label>
                    <div className="relative">
                      <KeyRound size={16} aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted" />
                      <input
                        id="reset-username"
                        name="reset-username"
                        type="text"
                        autoComplete="username"
                        placeholder="name@company.com"
                        value={resetEmail}
                        onChange={(event) => setResetEmail(event.target.value)}
                        className={`${inputClass} pl-10 pr-3`}
                      />
                    </div>
                  </div>

                  {info && (
                    <p className="rounded-md border border-teal/25 bg-teal-soft px-3 py-2 text-xs leading-relaxed text-teal">{info}</p>
                  )}

                  <button type="submit" className={primaryButtonClass}>
                    Submit
                  </button>

                  <div className="pt-1 text-xs">
                    <button
                      type="button"
                      onClick={() => switchMode("login")}
                      className="inline-flex items-center gap-1.5 font-semibold text-teal transition hover:text-teal-2"
                    >
                      <ArrowLeft size={13} aria-hidden="true" />
                      Back to Login
                    </button>
                  </div>
                </form>
              )}

              <div className="mt-8 border-t border-line pt-4 text-center text-[11px] leading-relaxed text-muted">
                <span className="inline-flex items-center gap-1.5">
                  <ShieldCheck size={13} aria-hidden="true" className="text-teal" />
                  Protected by Multi-Factor Authentication (MFA)
                </span>
              </div>
            </div>
          </div>
        </section>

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
