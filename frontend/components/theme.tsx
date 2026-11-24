'use client';

import { createContext, useContext, useEffect, useState } from 'react';
import { useTranslation } from '../lib/i18n';

export type Theme = 'light' | 'dark';

type ThemeContextValue = {
  theme: Theme;
  toggle: () => void;
};

const ThemeContext = createContext<ThemeContextValue>({
  theme: 'light',
  toggle: () => undefined,
});

const STORAGE_KEY = 'ourspace-theme';

function applyTheme(theme: Theme): void {
  document.documentElement.dataset.theme = theme;
  document.documentElement.style.colorScheme = theme;
}

export function ThemeProvider({ children }: { children: React.ReactNode }) {
  const [theme, setTheme] = useState<Theme>('light');

  useEffect(() => {
    const current = document.documentElement.dataset.theme === 'dark' ? 'dark' : 'light';
    setTheme(current);

    const media = window.matchMedia('(prefers-color-scheme: dark)');
    const onChange = (): void => {
      if (localStorage.getItem(STORAGE_KEY)) return;
      const next: Theme = media.matches ? 'dark' : 'light';
      applyTheme(next);
      setTheme(next);
    };
    media.addEventListener('change', onChange);
    return () => media.removeEventListener('change', onChange);
  }, []);

  function toggle(): void {
    const next: Theme = theme === 'dark' ? 'light' : 'dark';
    localStorage.setItem(STORAGE_KEY, next);
    applyTheme(next);
    setTheme(next);
  }

  return <ThemeContext.Provider value={{ theme, toggle }}>{children}</ThemeContext.Provider>;
}

export function useTheme(): ThemeContextValue {
  return useContext(ThemeContext);
}

export function ThemeToggle() {
  const { toggle } = useTheme();
  const { t } = useTranslation();
  return (
    <button
      type="button"
      className="os-theme-toggle"
      aria-label={t.shell.theme}
      title={t.shell.theme}
      onClick={toggle}
    >
      <span className="os-theme-icon-light" aria-hidden="true">
        ☾
      </span>
      <span className="os-theme-icon-dark" aria-hidden="true">
        ☀
      </span>
    </button>
  );
}
