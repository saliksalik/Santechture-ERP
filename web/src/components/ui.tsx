import type {
  ButtonHTMLAttributes,
  InputHTMLAttributes,
  ReactNode,
  TextareaHTMLAttributes,
} from "react";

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
      className={`rounded-2xl border border-line bg-card p-5 shadow-[0_1px_2px_rgba(16,24,40,0.04),0_10px_28px_-22px_rgba(16,24,40,0.25)] ${className}`}
    >
      {title && <h2 className="mb-4 text-base font-semibold text-ink">{title}</h2>}
      {children}
    </section>
  );
}

type ButtonVariant = "primary" | "secondary" | "danger" | "ghost";

const buttonStyles: Record<ButtonVariant, string> = {
  primary: "bg-teal text-white shadow-sm hover:brightness-95 disabled:opacity-50",
  secondary: "border border-line bg-card text-ink hover:border-teal/40 hover:bg-teal-soft/40",
  danger: "border border-danger/25 bg-danger/5 text-danger hover:bg-danger/10",
  ghost: "text-ink-2 hover:bg-teal-soft/60 hover:text-teal",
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
      className={`inline-flex items-center justify-center gap-1.5 rounded-lg font-medium transition focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40 disabled:cursor-not-allowed disabled:opacity-60 ${buttonSizes[size]} ${buttonStyles[variant]} ${className}`}
    />
  );
}

const fieldClass =
  "w-full rounded-lg border border-line bg-card px-3 py-2 text-sm text-ink shadow-[0_1px_2px_rgba(16,24,40,0.03)] outline-none transition placeholder:text-muted focus:border-teal focus:ring-2 focus:ring-teal/15";

export function TextInput(props: InputHTMLAttributes<HTMLInputElement>) {
  return <input {...props} className={`${fieldClass} ${props.className ?? ""}`} />;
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
      className={`w-full rounded-md border border-line bg-paper px-3 py-2 font-mono text-lg tracking-[0.3em] outline-none focus:border-teal ${className}`}
    />
  );
}

export function ErrorText({ message }: { message: string | null }) {
  if (!message) {
    return null;
  }
  return <p className="rounded-lg border border-danger/25 bg-danger/5 px-3 py-2 text-sm text-danger">{message}</p>;
}

export function SuccessText({ message }: { message: string | null }) {
  if (!message) {
    return null;
  }
  return <p className="rounded-lg border border-success/20 bg-success-soft px-3 py-2 text-sm text-success">{message}</p>;
}

type BadgeTone = "neutral" | "good" | "warn" | "bad";

const badgeTones: Record<BadgeTone, string> = {
  neutral: "bg-paper text-ink-2",
  good: "bg-success-soft text-success",
  warn: "bg-warn-soft text-warn",
  bad: "bg-danger/10 text-danger",
};

export function Badge({ tone = "neutral", children }: { tone?: BadgeTone; children: ReactNode }) {
  return (
    <span className={`inline-flex items-center rounded-md px-2 py-0.5 text-[11px] font-semibold ${badgeTones[tone]}`}>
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
  return (
    <div className="fixed inset-0 z-40 flex items-center justify-center bg-slate-900/45 p-4 backdrop-blur-[2px]">
      <div
        role="dialog"
        aria-modal="true"
        aria-label={title}
        className="max-h-[90vh] w-full max-w-xl overflow-y-auto rounded-2xl border border-line bg-card p-6 shadow-2xl"
      >
        <div className="mb-4 flex items-center justify-between gap-3">
          <h2 className="text-lg font-semibold text-ink">{title}</h2>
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
