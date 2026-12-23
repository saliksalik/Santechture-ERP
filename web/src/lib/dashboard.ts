import type { AuditModuleCount } from "./api/client";

export const palette = ["#5a6fd6", "#7b4a99", "#27a567", "#e0a03a", "#c75b8b", "#3a9fc4", "#8a63d2", "#8c93ad"];

const knownModuleColors: Record<string, string> = {
  auth: "#5a6fd6",
  user: "#7b4a99",
  role: "#3a9fc4",
  session: "#27a567",
  workflow: "#6d5bd0",
  approval: "#e0a03a",
  audit: "#c75b8b",
  document: "#8a63d2",
  procurement: "#4f6bd6",
  inventory: "#1fa265",
  finance: "#8a5bb0",
};

export function moduleOf(action: string) {
  return (action.split(".")[0] || "other").toLowerCase();
}

export function colorForModule(module: string) {
  const known = knownModuleColors[module];
  if (known) {
    return known;
  }
  let hash = 0;
  for (let index = 0; index < module.length; index += 1) {
    hash = (hash * 31 + module.charCodeAt(index)) >>> 0;
  }
  return palette[hash % palette.length];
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
  return [...head, { name: "other", count: restCount, share: total > 0 ? restCount / total : 0, color: "#a3a9c2" }];
}
