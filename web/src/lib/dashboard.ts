import type { AuditModuleCount } from "./api/client";

export const palette = ["#1a66d6", "#22c55e", "#f59e0b", "#8b5cf6", "#ec4899", "#14b8a6", "#f97316", "#64748b"];

const knownModuleColors: Record<string, string> = {
  auth: "#1a66d6",
  user: "#8b5cf6",
  role: "#0ea5e9",
  session: "#14b8a6",
  workflow: "#22c55e",
  approval: "#22c55e",
  audit: "#f59e0b",
  document: "#ec4899",
};

export function moduleOf(action: string) {
  return (action.split(".")[0] || "other").toLowerCase();
}

export function colorForModule(module: string) {
  return knownModuleColors[module] ?? "#64748b";
}

export function formatModuleLabel(module: string) {
  if (module === "other") {
    return "Other modules";
  }
  return module.replace(/_/g, " ");
}

export function formatDayLabel(isoDate: string) {
  const [year, month, day] = isoDate.split("-").map(Number);
  if (!year || !month || !day) {
    return isoDate;
  }
  return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString(undefined, {
    month: "short",
    day: "numeric",
    timeZone: "UTC",
  });
}

export type ChartPoint = { label: string; count: number };

export type DonutSegment = { name: string; count: number; share: number; color: string };

export function buildDonut(rows: AuditModuleCount[]): DonutSegment[] {
  const total = rows.reduce((sum, row) => sum + Number(row.count), 0);
  const usedColors = new Set<string>();
  const segments = rows
    .map((row, index) => {
      const count = Number(row.count);
      let color = knownModuleColors[row.module];
      if (!color || usedColors.has(color)) {
        color = palette.find((candidate) => !usedColors.has(candidate)) ?? palette[index % palette.length];
      }
      usedColors.add(color);
      return { name: row.module, count, share: total > 0 ? count / total : 0, color };
    })
    .sort((left, right) => right.count - left.count);
  if (segments.length <= 6) {
    return segments;
  }
  const head = segments.slice(0, 5);
  const restCount = segments.slice(5).reduce((sum, segment) => sum + segment.count, 0);
  return [...head, { name: "other", count: restCount, share: total > 0 ? restCount / total : 0, color: "#94a3b8" }];
}
