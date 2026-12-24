type Tone = "neutral" | "good" | "warn" | "bad";

type Numeric = number | string | null | undefined;

const moneyFormatter = new Intl.NumberFormat("en-US", { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export function num(value: Numeric): number {
  if (typeof value === "number") {
    return Number.isFinite(value) ? value : 0;
  }
  if (typeof value === "string" && value.trim() !== "") {
    const parsed = Number(value);
    return Number.isFinite(parsed) ? parsed : 0;
  }
  return 0;
}

export function money(value: Numeric): string {
  return moneyFormatter.format(num(value));
}

export function qty(value: Numeric): string {
  const parsed = num(value);
  return Number.isInteger(parsed) ? String(parsed) : new Intl.NumberFormat("en-US", { maximumFractionDigits: 4 }).format(parsed);
}

export function percent(value: Numeric, digits = 1): string {
  return `${new Intl.NumberFormat("en-US", { minimumFractionDigits: digits, maximumFractionDigits: digits }).format(num(value))}%`;
}

export function humanize(value: string | null | undefined): string {
  if (!value) {
    return "-";
  }
  return value.replace(/_/g, " ").replace(/\b\w/g, (char) => char.toUpperCase());
}

const statusTones: Record<string, Tone> = {
  approved: "good",
  released: "good",
  clean: "good",
  paid: "good",
  active: "good",
  posted: "good",
  completed: "good",
  adjusted: "good",
  open: "good",
  received: "good",
  ok: "good",
  unrestricted: "good",
  converted: "good",
  operational: "good",
  accept: "good",
  pass: "good",
  resolved: "good",
  packed: "good",
  confirmed: "good",
  fulfilled: "good",
  invoiced: "good",
  dispatched: "good",
  partially_fulfilled: "warn",
  partial: "warn",
  low: "warn",
  medium: "warn",
  credit_hold: "bad",
  high: "bad",
  in_progress: "warn",
  pending: "warn",
  submitted: "warn",
  hold: "warn",
  partially_received: "warn",
  counted: "warn",
  qc_hold: "warn",
  override: "warn",
  rescan: "warn",
  rework: "warn",
  minor: "warn",
  price_variance: "warn",
  qty_variance: "warn",
  maintenance: "warn",
  draft: "neutral",
  closed: "neutral",
  retired: "neutral",
  consumed: "neutral",
  decommissioned: "neutral",
  disposed: "neutral",
  blocked: "bad",
  rejected: "bad",
  reject: "bad",
  block: "bad",
  fail: "bad",
  major: "bad",
  critical: "bad",
  quarantined: "bad",
  scrap: "bad",
  disposal: "bad",
  refurbish: "warn",
  return: "good",
  cancelled: "bad",
  blacklisted: "bad",
  missing_receipt: "bad",
  down: "bad",
};

export function statusTone(status: string | null | undefined): Tone {
  return statusTones[(status ?? "").toLowerCase()] ?? "neutral";
}

export function todayIso(): string {
  return new Date().toISOString().slice(0, 10);
}

export function dateOnly(value: string | null | undefined): string {
  if (!value) {
    return "-";
  }
  return value.slice(0, 10);
}
