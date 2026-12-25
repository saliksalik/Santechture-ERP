import { useEffect, type ButtonHTMLAttributes, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from "react";

export function PageHeader({ title, subtitle, actions }: { title: string; subtitle?: string; actions?: ReactNode }) {
  return (
    <div className="mb-6 flex flex-wrap items-end justify-between gap-3">
      <div>
        <h1 className="text-2xl font-bold tracking-tight text-ink sm:text-3xl">{title}</h1>
        {subtitle && <p className="mt-1.5 text-sm text-ink-2">{subtitle}</p>}
      </div>
      {actions && <div className="flex items-center gap-2">{actions}</div>}
    </div>
  );
}

export function Card({ title, children, className = "" }: { title?: string; children: ReactNode; className?: string }) {
  return (
    <section
      className={`rounded-lg border border-line bg-card p-5 shadow-[0_1px_2px_rgba(24,32,74,0.05),0_12px_30px_-24px_rgba(42,54,124,0.38)] ${className}`}
    >
      {title && <h2 className="mb-4 text-[15px] font-semibold tracking-[0.01em] text-ink">{title}</h2>}
      {children}
    </section>
  );
}

type ButtonVariant = "primary" | "secondary" | "danger" | "ghost";

const buttonStyles: Record<ButtonVariant, string> = {
  primary: "bg-teal text-white shadow-[0_8px_18px_-10px_color-mix(in_srgb,var(--color-teal)_80%,transparent)] hover:bg-teal-2 disabled:opacity-50",
  secondary: "border border-line bg-card text-ink hover:border-teal/40 hover:bg-teal-soft/60",
  danger: "border border-danger/25 bg-danger/5 text-danger hover:bg-danger/10",
  ghost: "text-ink-2 hover:bg-teal-soft/70 hover:text-teal",
};

const buttonSizes = {
  sm: "px-3 py-1.5 text-xs",
  md: "px-3.5 py-2 text-sm",
};

export function Button({
  variant = "primary",
  size = "md",
  className = "",
  type = "button",
  ...props
}: ButtonHTMLAttributes<HTMLButtonElement> & { variant?: ButtonVariant; size?: keyof typeof buttonSizes }) {
  return (
    <button
      {...props}
      type={type}
      className={`inline-flex items-center justify-center gap-1.5 rounded-md font-medium transition focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40 disabled:cursor-not-allowed disabled:opacity-60 ${buttonSizes[size]} ${buttonStyles[variant]} ${className}`}
    />
  );
}

const fieldClass =
  "w-full rounded-md border border-line bg-card px-3 py-2 text-sm text-ink shadow-[0_1px_2px_rgba(16,24,40,0.03)] outline-none transition placeholder:text-muted focus:border-teal focus:ring-2 focus:ring-teal/15";

export function TextInput(props: InputHTMLAttributes<HTMLInputElement>) {
  return <input {...props} className={`${fieldClass} ${props.className ?? ""}`} />;
}

export function Select(props: SelectHTMLAttributes<HTMLSelectElement>) {
  return <select {...props} className={`${fieldClass} ${props.className ?? ""}`} />;
}

export function TextArea(props: TextareaHTMLAttributes<HTMLTextAreaElement>) {
  return <textarea {...props} className={`${fieldClass} font-mono text-xs ${props.className ?? ""}`} />;
}

export function CodeInput({ className = "", ...props }: InputHTMLAttributes<HTMLInputElement>) {
  return (
    <input
      inputMode="numeric"
      autoComplete="one-time-code"
      placeholder="123456"
      {...props}
      className={`w-full rounded-md border border-line bg-paper px-3 py-2 font-mono text-lg tracking-[0.3em] outline-none focus:border-teal focus:ring-2 focus:ring-teal/15 ${className}`}
    />
  );
}

export function ErrorText({ message }: { message: string | null }) {
  if (!message) {
    return null;
  }
  return <p className="rounded-md border border-danger/25 bg-danger/5 px-3 py-2 text-sm text-danger">{message}</p>;
}

export function SuccessText({ message }: { message: string | null }) {
  if (!message) {
    return null;
  }
  return <p className="rounded-md border border-success/20 bg-success-soft px-3 py-2 text-sm text-success">{message}</p>;
}

type BadgeTone = "neutral" | "good" | "warn" | "bad";

const badgeTones: Record<BadgeTone, string> = {
  neutral: "bg-teal-soft text-ink-2",
  good: "bg-success-soft text-success",
  warn: "bg-warn-soft text-warn",
  bad: "bg-danger/10 text-danger",
};

export function Badge({ tone = "neutral", children }: { tone?: BadgeTone; children: ReactNode }) {
  return (
    <span className={`inline-flex items-center whitespace-nowrap rounded px-2 py-0.5 text-[11px] font-semibold ${badgeTones[tone]}`}>
      {children}
    </span>
  );
}

export function Modal({
  open,
  title,
  onClose,
  children,
  footer,
}: {
  open: boolean;
  title: string;
  onClose: () => void;
  children: ReactNode;
  footer?: ReactNode;
}) {
  if (!open) {
    return null;
  }
  return <ModalDialog title={title} onClose={onClose} footer={footer}>{children}</ModalDialog>;
}

function ModalDialog({
  title,
  onClose,
  children,
  footer,
}: {
  title: string;
  onClose: () => void;
  children: ReactNode;
  footer?: ReactNode;
}) {
  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        onClose();
      }
    }
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [onClose]);

  return (
    <div className="fixed inset-0 z-40 flex items-center justify-center bg-[#1b2250]/55 p-4 backdrop-blur-[2px]">
      <div
        role="dialog"
        aria-modal="true"
        aria-label={title}
        className="max-h-[90vh] w-full max-w-xl overflow-y-auto rounded-lg border border-line bg-card p-6 shadow-2xl"
      >
        <div className="mb-4 flex items-center justify-between gap-3 border-b border-line pb-3">
          <h2 className="text-base font-semibold text-ink">{title}</h2>
          <Button variant="ghost" onClick={onClose} aria-label="Close" className="px-2.5 py-1.5">
            Close
          </Button>
        </div>
        <div className="space-y-3">{children}</div>
        {footer && <div className="mt-5 flex justify-end gap-2">{footer}</div>}
      </div>
    </div>
  );
}

export function LoadingText() {
  return <p className="text-sm text-muted">Loading…</p>;
}

export function StatCard({
  label,
  value,
  hint,
  hintTone = "muted",
  valueClassName = "",
}: {
  label: string;
  value: ReactNode;
  hint?: ReactNode;
  hintTone?: "muted" | "good" | "warn" | "bad";
  valueClassName?: string;
}) {
  const hintClass = hintTone === "good" ? "text-success" : hintTone === "warn" ? "text-warn" : hintTone === "bad" ? "text-danger" : "text-muted";
  return (
    <Card>
      <div className="text-xs font-semibold tracking-[0.02em] text-muted">{label}</div>
      <div className={`mt-1 text-2xl font-bold tracking-tight ${valueClassName || "text-ink"}`}>{value}</div>
      {hint !== undefined && <div className={`mt-1 text-xs ${hintClass}`}>{hint}</div>}
    </Card>
  );
}

export function ProgressBar({ value, className = "" }: { value: number; className?: string }) {
  const tone = value > 100 ? "bg-danger" : value > 85 ? "bg-warn" : "bg-teal";
  return (
    <div className={`h-1.5 overflow-hidden rounded-full bg-paper ${className}`}>
      <div className={`h-full rounded-full ${tone}`} style={{ width: `${Math.min(100, Math.max(0, value))}%` }} />
    </div>
  );
}
