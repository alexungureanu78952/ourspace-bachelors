'use client';

import { useTheme } from '@/shared/theme/ThemeProvider';
import { useTranslation } from '@/shared/i18n';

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
