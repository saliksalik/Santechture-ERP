import { Moon, Sun } from "lucide-react";
import { useEffect, useState } from "react";

type Theme = "light" | "dark";

const storageKey = "santechture.theme";

function currentTheme(): Theme {
  return document.documentElement.classList.contains("dark") ? "dark" : "light";
}

export function ThemeToggle() {
  const [theme, setTheme] = useState<Theme>(currentTheme);
  const isDark = theme === "dark";
  const label = isDark ? "Light mode" : "Dark mode";

  useEffect(() => {
    document.documentElement.classList.toggle("dark", theme === "dark");
    try {
      window.localStorage.setItem(storageKey, theme);
    } catch {
      // Storage may be unavailable in private mode; the toggle still works for this page.
    }
  }, [theme]);

  return (
    <button
      type="button"
      title="Switch color theme"
      aria-label={label}
      onClick={() => setTheme(isDark ? "light" : "dark")}
      className="inline-flex h-9 w-9 items-center justify-center rounded-full border border-line bg-card text-ink-2 transition hover:border-teal/40 hover:bg-teal-soft hover:text-teal focus:outline-none focus-visible:ring-2 focus-visible:ring-teal/40"
    >
      {isDark ? <Sun size={17} /> : <Moon size={17} />}
    </button>
  );
}
