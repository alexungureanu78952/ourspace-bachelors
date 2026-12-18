import type { CSSProperties } from 'react';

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
