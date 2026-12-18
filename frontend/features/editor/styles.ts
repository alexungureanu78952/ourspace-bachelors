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
  color: 'var(--text-muted)',
  fontSize: 12,
  lineHeight: 1.5,
  marginBottom: 12,
};

export const two: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(9rem, 1fr))',
  gap: 10,
  marginTop: 8,
};

export const card: CSSProperties = {
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-control)',
  background: 'var(--surface-2)',
  padding: '12px 14px',
  display: 'flex',
  flexDirection: 'column',
  gap: 6,
  cursor: 'grab',
};

export const tiny: CSSProperties = { ...ghostBtn, padding: '3px 8px', fontSize: 11 };

export const socialSlot: CSSProperties = {
  fontSize: 12,
  padding: '4px 9px',
  borderRadius: 999,
  border: '1px dashed var(--border)',
  color: 'var(--text-muted)',
  background: 'var(--surface-2)',
};
