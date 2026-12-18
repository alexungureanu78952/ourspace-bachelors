'use client';

import { useTranslation, type Locale } from '@/shared/i18n';
import { ghostBtn } from '@/shared/components/styles';

// ── Language switcher ─────────────────────────────────────────────────────────

const LOCALES: { value: Locale; label: string }[] = [
  { value: 'en', label: 'EN' },
  { value: 'ro', label: 'RO' },
];

export function LanguageSwitcher() {
  const { locale, setLocale } = useTranslation();
  return (
    <div style={{ display: 'flex', gap: 4 }}>
      {LOCALES.map(({ value, label }) => (
        <button
          key={value}
          onClick={() => setLocale(value)}
          style={{
            ...ghostBtn,
            fontWeight: locale === value ? 700 : 400,
            color: locale === value ? 'var(--text)' : 'var(--text-muted)',
            borderColor: locale === value ? 'var(--accent)' : 'var(--border)',
            padding: '4px 9px',
            fontSize: 12,
          }}
        >
          {label}
        </button>
      ))}
    </div>
  );
}
