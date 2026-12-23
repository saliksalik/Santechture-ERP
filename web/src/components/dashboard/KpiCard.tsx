import { CircleAlert, TrendingUp, type LucideIcon } from "lucide-react";
import { Link } from "react-router";

export type Kpi = {
  label: string;
  description: string;
  value: string;
  hint: string;
  hintTone?: "muted" | "success" | "warn";
  icon: LucideIcon;
  accent?: string;
  to?: string;
};

const hintToneClass: Record<NonNullable<Kpi["hintTone"]>, string> = {
  muted: "text-muted",
  success: "text-success",
  warn: "text-warn",
};

export function KpiCard({ item }: { item: Kpi }) {
  const Icon = item.icon;
  const tone = item.hintTone ?? "muted";
  const accent = item.accent ?? "var(--color-teal)";
  const body = (
    <>
      <div className="flex items-start justify-between gap-2">
        <div className="min-w-0">
          <div className="truncate text-[11px] font-semibold tracking-[0.04em] text-muted">{item.label}</div>
          <div className="mt-1.5 text-[26px] font-bold leading-none tracking-tight text-ink">{item.value}</div>
        </div>
        <span
          className="grid h-9 w-9 shrink-0 place-items-center rounded-md"
          style={{ color: accent, backgroundColor: `color-mix(in srgb, ${accent} 14%, transparent)` }}
        >
          <Icon size={18} aria-hidden="true" />
        </span>
      </div>
      <div className="mt-3 flex items-center gap-3">
        <div className="h-1 w-full max-w-[68px] overflow-hidden rounded-full bg-paper">
          <div className="h-full w-2/3 rounded-full" style={{ backgroundColor: accent }} />
        </div>
        <div className={`flex min-w-0 flex-1 items-center gap-1 text-[11px] font-medium ${hintToneClass[tone]}`}>
          {tone === "success" && <TrendingUp size={12} aria-hidden="true" className="shrink-0" />}
          {tone === "warn" && <CircleAlert size={12} aria-hidden="true" className="shrink-0" />}
          <span className="truncate">{item.hint}</span>
        </div>
      </div>
    </>
  );
  const baseClass =
    "block rounded-lg border border-line bg-card p-4 shadow-[0_1px_2px_rgba(24,32,74,0.05),0_12px_26px_-22px_rgba(42,54,124,0.35)] transition";
  if (!item.to) {
    return (
      <div className={baseClass} title={item.description}>
        {body}
      </div>
    );
  }
  return (
    <Link
      to={item.to}
      title={item.description}
      className={`${baseClass} hover:-translate-y-0.5 hover:border-teal/40 hover:shadow-[0_16px_30px_-20px_rgba(79,93,186,0.55)]`}
    >
      {body}
    </Link>
  );
}
