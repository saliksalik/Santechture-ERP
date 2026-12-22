import { CircleAlert, TrendingUp, type LucideIcon } from "lucide-react";
import { Link } from "react-router";

export type Kpi = {
  label: string;
  description: string;
  value: string;
  hint: string;
  hintTone?: "muted" | "success" | "warn";
  icon: LucideIcon;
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
  const body = (
    <>
      <div className="flex items-center gap-3">
        <span className="grid h-11 w-11 shrink-0 place-items-center rounded-full bg-teal-soft text-teal">
          <Icon size={20} aria-hidden="true" />
        </span>
        <div className="min-w-0">
          <div className="truncate text-xs font-medium text-muted">{item.label}</div>
          <div className="mt-1 text-2xl font-bold leading-none tracking-tight text-ink">{item.value}</div>
        </div>
      </div>
      <div className={`mt-3.5 flex items-center gap-1.5 text-[11px] font-medium ${hintToneClass[tone]}`}>
        {tone === "success" && <TrendingUp size={13} aria-hidden="true" />}
        {tone === "warn" && <CircleAlert size={13} aria-hidden="true" />}
        <span className="truncate">{item.hint}</span>
      </div>
    </>
  );
  const baseClass =
    "block rounded-2xl border border-line bg-card p-4 shadow-[0_1px_2px_rgba(16,24,40,0.04),0_10px_28px_-22px_rgba(16,24,40,0.25)] transition";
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
      className={`${baseClass} hover:-translate-y-0.5 hover:border-teal/40 hover:shadow-[0_14px_30px_-18px_rgba(26,102,214,0.45)]`}
    >
      {body}
    </Link>
  );
}
