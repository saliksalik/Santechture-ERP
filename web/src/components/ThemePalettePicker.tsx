import { Check, Palette, X } from "lucide-react";
import { useEffect, useRef, useState } from "react";

import { colorThemes, useColorTheme } from "../lib/theme";

export function ThemeSwatchGrid() {
  const { themeId, setTheme } = useColorTheme();
  return (
    <div className="grid grid-cols-3 gap-2">
      {colorThemes.map((theme) => {
        const active = theme.id === themeId;
        return (
          <button
            key={theme.id}
            type="button"
            title={`${theme.name} theme`}
            aria-label={`${theme.name} theme`}
            aria-pressed={active}
            onClick={() => setTheme(theme.id)}
            className={`flex flex-col items-center gap-1.5 rounded-md border px-2 py-2 text-[11px] font-medium transition ${
              active ? "border-teal bg-teal-soft text-teal" : "border-line text-ink-2 hover:border-teal/40 hover:bg-paper"
            }`}
          >
            <span
              className="grid h-7 w-7 place-items-center rounded-full shadow-sm"
              style={{ background: `linear-gradient(135deg, ${theme.swatch}, ${theme.swatchDeep})` }}
            >
              {active && <Check size={13} aria-hidden="true" strokeWidth={3} className="text-white" />}
            </span>
            <span className="max-w-full truncate">{theme.name}</span>
          </button>
        );
      })}
    </div>
  );
}

export function ThemePalettePicker({ className }: { className?: string }) {
  const [open, setOpen] = useState(false);
  const wrapRef = useRef<HTMLDivElement>(null);
  const { themeId } = useColorTheme();
  const activeTheme = colorThemes.find((theme) => theme.id === themeId) ?? colorThemes[0];

  useEffect(() => {
    if (!open) {
      return;
    }
    function onPointerDown(event: MouseEvent) {
      if (wrapRef.current && !wrapRef.current.contains(event.target as Node)) {
        setOpen(false);
      }
    }
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        setOpen(false);
      }
    }
    document.addEventListener("mousedown", onPointerDown);
    window.addEventListener("keydown", onKeyDown);
    return () => {
      document.removeEventListener("mousedown", onPointerDown);
      window.removeEventListener("keydown", onKeyDown);
    };
  }, [open]);

  return (
    <div ref={wrapRef} className="relative">
      <button
        type="button"
        title={`Color palette · ${activeTheme.name}`}
        aria-label="Color palette"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
        className={className}
      >
        <Palette size={17} aria-hidden="true" />
      </button>
      {open && (
        <div className="dash-pop absolute right-0 top-full z-50 mt-2 w-[292px] rounded-lg border border-line bg-card p-3 text-ink shadow-2xl">
          <div className="mb-2.5 flex items-start justify-between gap-2">
            <div>
              <div className="text-[11px] font-bold uppercase tracking-[0.14em] text-ink">Color Palette</div>
              <div className="mt-0.5 text-[11px] text-muted">Current: {activeTheme.name}</div>
            </div>
            <button
              type="button"
              onClick={() => setOpen(false)}
              aria-label="Close color palette"
              className="text-muted transition hover:text-ink"
            >
              <X size={15} aria-hidden="true" />
            </button>
          </div>
          <ThemeSwatchGrid />
          <p className="mt-2.5 text-[11px] leading-relaxed text-muted">
            Saved in this browser and applied across SERP, including Login.
          </p>
        </div>
      )}
    </div>
  );
}
