import { useSyncExternalStore } from "react";

export type ColorThemeId =
  | "indigo"
  | "blue"
  | "sky"
  | "teal"
  | "emerald"
  | "amber"
  | "orange"
  | "rose"
  | "crimson"
  | "violet"
  | "purple"
  | "slate";

export type ColorTheme = {
  id: ColorThemeId;
  name: string;
  swatch: string;
  swatchDeep: string;
};

export const colorThemes: ColorTheme[] = [
  { id: "indigo", name: "Indigo", swatch: "#4f5dba", swatchDeep: "#3c4a9f" },
  { id: "blue", name: "Blue", swatch: "#2563eb", swatchDeep: "#1d4ed8" },
  { id: "sky", name: "Sky", swatch: "#0284c7", swatchDeep: "#0369a1" },
  { id: "teal", name: "Teal", swatch: "#0f8f8a", swatchDeep: "#0b6f6b" },
  { id: "emerald", name: "Emerald", swatch: "#1f9a62", swatchDeep: "#16784c" },
  { id: "amber", name: "Amber", swatch: "#b45309", swatchDeep: "#92400e" },
  { id: "orange", name: "Orange", swatch: "#c2410c", swatchDeep: "#9a3412" },
  { id: "rose", name: "Rose", swatch: "#be3455", swatchDeep: "#9c2743" },
  { id: "crimson", name: "Crimson", swatch: "#b91c1c", swatchDeep: "#991b1b" },
  { id: "violet", name: "Violet", swatch: "#7c3aed", swatchDeep: "#6d28d9" },
  { id: "purple", name: "Purple", swatch: "#7b4a99", swatchDeep: "#62377d" },
  { id: "slate", name: "Slate", swatch: "#475569", swatchDeep: "#334155" },
];

const storageKey = "serp.palette";
const listeners = new Set<() => void>();

function isThemeId(value: string | null | undefined): value is ColorThemeId {
  return Boolean(value && colorThemes.some((theme) => theme.id === value));
}

function readStoredTheme(): ColorThemeId {
  if (typeof window === "undefined") {
    return "indigo";
  }
  try {
    const stored = window.localStorage.getItem(storageKey);
    if (isThemeId(stored)) {
      return stored;
    }
  } catch {
    // Storage may be unavailable in private mode; fall back to the default palette.
  }
  return "indigo";
}

let currentTheme: ColorThemeId = readStoredTheme();

function syncDocument(id: ColorThemeId) {
  if (typeof document !== "undefined") {
    document.documentElement.dataset.theme = id;
  }
}

syncDocument(currentTheme);

export function getColorTheme(): ColorThemeId {
  return currentTheme;
}

export function setColorTheme(id: ColorThemeId) {
  if (!isThemeId(id)) {
    return;
  }
  currentTheme = id;
  syncDocument(id);
  try {
    window.localStorage.setItem(storageKey, id);
  } catch {
    // Storage may be unavailable in private mode; the theme still applies for this session.
  }
  listeners.forEach((listener) => listener());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function useColorTheme() {
  const themeId = useSyncExternalStore(subscribe, getColorTheme, () => "indigo" as ColorThemeId);
  return { themeId, setTheme: setColorTheme };
}
