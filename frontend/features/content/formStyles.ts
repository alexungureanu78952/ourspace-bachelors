import type { CSSProperties } from 'react';
import { ghostBtn } from '@/shared/components/styles';

export const fieldset: CSSProperties = {
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  background: 'var(--surface)',
  padding: '20px 22px 22px',
  margin: 0,
  display: 'flex',
  flexDirection: 'column',
  gap: 16,
  boxShadow: 'var(--shadow-soft)',
};

export const legend: CSSProperties = {
  fontSize: 12,
  fontWeight: 700,
  letterSpacing: '0.1em',
  textTransform: 'uppercase',
  color: 'var(--secondary)',
  padding: '0 8px',
};

export const twoColumns: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(14rem, 1fr))',
  gap: 14,
};

export const card: CSSProperties = {
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-control)',
  background: 'var(--surface-2)',
  padding: '14px 16px',
  display: 'flex',
  flexDirection: 'column',
};

export const optionalStyle: CSSProperties = { fontWeight: 400, color: 'var(--text-muted)' };

export const removeButton: CSSProperties = {
  ...ghostBtn,
  alignSelf: 'flex-start',
  marginTop: 10,
  color: 'var(--error-text)',
};
