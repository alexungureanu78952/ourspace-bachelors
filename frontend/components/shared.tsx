'use client';

import type { CSSProperties } from 'react';
import Link from 'next/link';
import { usePathname } from 'next/navigation';
import { getMe, getModerationAccess, signOut, type CurrentUser } from '../lib/api';
import { useEffect, useState } from 'react';
import { useTranslation, type Locale } from '../lib/i18n';
import { ThemeToggle } from './theme';

// ── Auth guard hook ───────────────────────────────────────────────────────────

export type AuthState =
  { kind: 'loading' } | { kind: 'unauthenticated' } | { kind: 'ready'; user: CurrentUser };

export function useAuth(): AuthState {
  const [state, setState] = useState<AuthState>({ kind: 'loading' });

  useEffect(() => {
    getMe()
      .then((user) => {
        if (!user) {
          window.location.replace('/');
        } else {
          setState({ kind: 'ready', user });
        }
      })
      .catch(() => {
        window.location.replace('/');
      });
  }, []);

  return state;
}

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

// ── Shell ─────────────────────────────────────────────────────────────────────

export function Shell({
  user,
  children,
  wide = false,
}: {
  user: CurrentUser;
  children: React.ReactNode;
  wide?: boolean;
}) {
  const { t } = useTranslation();
  const pathname = usePathname();
  const [moderator, setModerator] = useState(false);
  const displayName = user.name ?? user.userId.slice(0, 8) + '…';

  useEffect(() => {
    getModerationAccess()
      .then(setModerator)
      .catch(() => setModerator(false));
  }, []);
  return (
    <div
      style={{
        minHeight: '100vh',
        background: 'var(--bg)',
        display: 'flex',
        flexDirection: 'column',
      }}
    >
      <header className="os-topbar">
        <a href="#main-content" className="os-skip-link">
          {t.shell.skipToContent}
        </a>
        <div style={{ display: 'flex', alignItems: 'center', gap: 20, minWidth: 0 }}>
          <Link
            href="/profile"
            style={{
              fontSize: 14,
              fontWeight: 700,
              color: 'var(--accent)',
              letterSpacing: '0.06em',
              textDecoration: 'none',
            }}
          >
            ✦ OurSpace
          </Link>
          <nav className="os-nav" aria-label="Main">
            {[
              ['/profile', t.shell.profile],
              ['/edit', t.shell.content],
              ['/gallery', t.shell.gallery],
              ['/editor', t.shell.editor],
              ['/design', t.shell.code],
              ...(moderator ? [['/moderation', t.shell.moderation] as const] : []),
            ].map(([href, text]) => (
              <Link
                key={href}
                href={href}
                className="os-nav-link"
                aria-current={pathname === href ? 'page' : undefined}
              >
                {text}
              </Link>
            ))}
          </nav>
        </div>
        <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
          <LanguageSwitcher />
          <ThemeToggle />
          <span
            style={{
              fontSize: 13,
              color: 'var(--text-muted)',
              maxWidth: 220,
              overflow: 'hidden',
              textOverflow: 'ellipsis',
              whiteSpace: 'nowrap',
            }}
          >
            {displayName}
          </span>
          <button onClick={() => void signOut()} style={ghostBtn}>
            {t.shell.signOut}
          </button>
        </div>
      </header>
      <main
        id="main-content"
        tabIndex={-1}
        style={{
          flex: 1,
          maxWidth: wide ? 1280 : 620,
          width: '100%',
          margin: '0 auto',
          padding: wide ? '34px 22px 56px' : '64px 22px 80px',
          animation: 'fadeIn 0.2s ease',
        }}
      >
        {children}
      </main>
    </div>
  );
}

// ── Spinner ───────────────────────────────────────────────────────────────────

export function Spinner() {
  return (
    <div style={centered}>
      <div
        style={{
          width: 36,
          height: 36,
          border: '3px solid var(--border)',
          borderTopColor: 'var(--accent)',
          borderRadius: '50%',
          animation: 'spin 0.75s linear infinite',
        }}
      />
    </div>
  );
}

// ── Error banner ──────────────────────────────────────────────────────────────

export function ErrorBanner({ message }: { message: string }) {
  return (
    <div
      role="alert"
      style={{
        background: 'var(--error-bg)',
        border: '1px solid var(--error-border)',
        color: 'var(--error-text)',
        borderRadius: 'var(--radius-control)',
        padding: '13px 16px',
        marginBottom: 28,
        fontSize: 14,
      }}
    >
      {message}
    </div>
  );
}

// ── Shared styles ─────────────────────────────────────────────────────────────

export const centered: CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'center',
  minHeight: '100vh',
};

export const accentBtn: CSSProperties = {
  display: 'inline-block',
  background: 'var(--accent)',
  color: 'var(--accent-text)',
  fontWeight: 650,
  fontSize: 14,
  letterSpacing: '0.005em',
  padding: '11px 22px',
  borderRadius: 'var(--radius-control)',
  border: '1px solid transparent',
  textDecoration: 'none',
  cursor: 'pointer',
  transition: 'background 0.15s ease, transform 0.15s ease',
  boxShadow: '0 1px 0 rgba(255, 255, 255, 0.12) inset',
};

export const ghostBtn: CSSProperties = {
  fontSize: 13,
  fontWeight: 500,
  color: 'var(--text-muted)',
  background: 'transparent',
  border: '1px solid var(--border)',
  padding: '7px 13px',
  borderRadius: 'var(--radius-control)',
  cursor: 'pointer',
};

export const input: CSSProperties = {
  width: '100%',
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  color: 'var(--text)',
  borderRadius: 'var(--radius-control)',
  padding: '11px 14px',
  fontSize: 15,
  outline: 'none',
};

export const label: CSSProperties = {
  display: 'block',
  fontSize: 12.5,
  fontWeight: 600,
  color: 'var(--text-muted)',
  letterSpacing: '0.015em',
  marginBottom: 7,
};
