import type { CSSProperties } from 'react';
import { ghostBtn } from '@/shared/components/styles';

export const panel: CSSProperties = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  padding: '20px 22px',
  boxShadow: 'var(--shadow-soft)',
};

export const heading: CSSProperties = {
  fontSize: 15,
  fontWeight: 700,
  letterSpacing: '-0.01em',
  marginBottom: 10,
};

export const hint: CSSProperties = {
  color: 'var(--text-faint)',
  fontSize: 12,
  marginTop: 6,
};

export const searchErrorRow: CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'space-between',
  gap: 10,
  flexWrap: 'wrap',
  marginTop: 10,
};

export const list: CSSProperties = { listStyle: 'none', display: 'grid', gap: 10 };

export const row: CSSProperties = {
  display: 'flex',
  justifyContent: 'space-between',
  alignItems: 'center',
  gap: 10,
  flexWrap: 'wrap',
  padding: '10px 12px',
  border: '1px solid var(--border)',
  borderRadius: 8,
};

export const actions: CSSProperties = {
  display: 'flex',
  gap: 8,
  flexWrap: 'wrap',
  alignItems: 'center',
};

export const emptyText: CSSProperties = { color: 'var(--text-muted)', fontSize: 13 };

export const confirmText: CSSProperties = {
  color: 'var(--text-muted)',
  fontSize: 12,
  maxWidth: 320,
};

export const person: CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  gap: 10,
  minWidth: 0,
  flex: '1 1 190px',
};

export const avatar: CSSProperties = {
  width: 36,
  height: 36,
  borderRadius: '50%',
  objectFit: 'cover',
  border: '1px solid var(--border)',
  flex: '0 0 auto',
};

export const avatarFallback: CSSProperties = {
  width: 36,
  height: 36,
  borderRadius: '50%',
  border: '1px solid var(--border)',
  background: 'var(--surface-2)',
  color: 'var(--text-muted)',
  display: 'inline-flex',
  alignItems: 'center',
  justifyContent: 'center',
  fontWeight: 700,
  fontSize: 14,
  flex: '0 0 auto',
};

export const personText: CSSProperties = { display: 'grid', minWidth: 0 };

export const personLink: CSSProperties = {
  display: 'grid',
  minWidth: 0,
  color: 'inherit',
  textDecoration: 'none',
};

export const name: CSSProperties = {
  fontSize: 14,
  overflow: 'hidden',
  textOverflow: 'ellipsis',
  whiteSpace: 'nowrap',
};

export const handleText: CSSProperties = {
  color: 'var(--text-muted)',
  fontSize: 12,
  overflow: 'hidden',
  textOverflow: 'ellipsis',
  whiteSpace: 'nowrap',
};

export const metaText: CSSProperties = {
  color: 'var(--text-faint)',
  fontSize: 11,
  marginTop: 2,
};

export const badge: CSSProperties = {
  display: 'inline-flex',
  alignItems: 'center',
  padding: '5px 10px',
  borderRadius: 'var(--radius-pill)',
  background: 'var(--surface-2)',
  color: 'var(--text-muted)',
  fontSize: 12,
  fontWeight: 600,
};

export const dangerBtn: CSSProperties = {
  ...ghostBtn,
  borderColor: 'var(--error-border)',
  color: 'var(--error-text)',
};
