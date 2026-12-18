import type { CSSProperties } from 'react';

export const panel: CSSProperties = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  padding: '20px 22px',
  boxShadow: 'var(--shadow-soft)',
};

export const manifestGrid: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
  gap: 12,
  margin: 0,
};

export const value: CSSProperties = {
  margin: '2px 0 0',
  fontSize: 13,
  overflowWrap: 'anywhere',
};

export const codeEditor: CSSProperties = {
  width: '100%',
  fontFamily: 'var(--font-mono)',
  fontSize: 13,
  lineHeight: 1.55,
  padding: 14,
  background: 'var(--surface-2)',
  color: 'var(--text)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-control)',
  resize: 'vertical',
  tabSize: 2,
};
