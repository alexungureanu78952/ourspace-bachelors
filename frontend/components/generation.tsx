'use client';

import type { CSSProperties } from 'react';
import { TEMPLATES } from '../../runtime/document/src/templates.js';
import type { GenerationMode } from '../lib/api';
import { useTranslation } from '../lib/i18n';
import { ghostBtn } from './shared';

const PRIMARY_CHOICES = ['new', 'theme', 'ranked', 'repair'] as const;
type PrimaryChoice = (typeof PRIMARY_CHOICES)[number];

export function GenerationModePicker({
  mode,
  canRepair,
  onChange,
}: {
  mode: GenerationMode;
  canRepair: boolean;
  onChange: (mode: GenerationMode) => void;
}) {
  const { t } = useTranslation();
  const creating = mode === 'document' || mode === 'plan';
  const active: PrimaryChoice =
    mode === 'document' || mode === 'plan' ? 'new' : (mode as PrimaryChoice);
  const hint = creating
    ? mode === 'document'
      ? t.generation.freeformHint
      : t.generation.guidedHint
    : mode === 'repair' && !canRepair
      ? t.generation.repairUnavailable
      : t.generation.hints[mode];

  function choose(choice: PrimaryChoice): void {
    if (choice === 'new') {
      if (!creating) onChange('plan');
      return;
    }
    onChange(choice);
  }

  return (
    <div>
      <div
        role="group"
        aria-label={t.design.ai.title}
        style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}
      >
        {PRIMARY_CHOICES.map((choice) => {
          const disabled = choice === 'repair' && !canRepair;
          const selected = active === choice;
          return (
            <button
              key={choice}
              type="button"
              aria-pressed={selected}
              disabled={disabled}
              onClick={() => choose(choice)}
              style={{
                ...ghostBtn,
                fontWeight: selected ? 700 : 500,
                color: selected ? 'var(--accent)' : 'var(--text-muted)',
                borderColor: selected ? 'var(--accent)' : 'var(--border)',
                background: selected ? 'var(--accent-soft)' : 'transparent',
                opacity: disabled ? 0.5 : 1,
                cursor: disabled ? 'not-allowed' : 'pointer',
              }}
            >
              {choice === 'new' ? t.generation.newDesign : t.generation.modes[choice]}
            </button>
          );
        })}
      </div>
      {creating && (
        <div style={{ marginTop: 9 }}>
          <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>{t.generation.strategy}</span>
          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 4 }}>
            {(['plan', 'document'] as const).map((strategy) => {
              const selected = mode === strategy;
              return (
                <button
                  key={strategy}
                  type="button"
                  aria-pressed={selected}
                  onClick={() => onChange(strategy)}
                  style={{
                    ...ghostBtn,
                    fontSize: 12,
                    padding: '5px 9px',
                    fontWeight: selected ? 700 : 500,
                    color: selected ? 'var(--accent)' : 'var(--text-muted)',
                    borderColor: selected ? 'var(--accent)' : 'var(--border)',
                    background: selected ? 'var(--accent-soft)' : 'transparent',
                  }}
                >
                  {strategy === 'plan' ? t.generation.guided : t.generation.freeform}
                </button>
              );
            })}
          </div>
        </div>
      )}
      <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 7 }}>{hint}</p>
    </div>
  );
}

export function TemplatePicker({
  selectedId,
  onPick,
  hint,
}: {
  selectedId: string | null;
  onPick: (id: string) => void;
  hint?: string | null;
}) {
  const { t, locale } = useTranslation();
  const text = hint === undefined ? t.generation.templateHint : hint;
  return (
    <div>
      {text && <p style={{ fontSize: 12, color: 'var(--text-muted)', marginBottom: 7 }}>{text}</p>}
      <div
        style={{
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(170px, 1fr))',
          gap: 8,
        }}
      >
        {TEMPLATES.map((template) => {
          const selected = selectedId === template.id;
          return (
            <button
              key={template.id}
              type="button"
              aria-pressed={selected}
              onClick={() => onPick(template.id)}
              style={{
                ...card,
                borderColor: selected ? 'var(--accent)' : 'var(--border)',
                background: selected ? 'var(--surface-2)' : 'var(--surface)',
              }}
            >
              <span style={{ display: 'flex', gap: 4 }} aria-hidden="true">
                {[
                  template.defaultTheme.palette.accent,
                  template.defaultTheme.palette.background,
                  template.defaultTheme.palette.text,
                  template.defaultTheme.palette.border,
                ].map((color) => (
                  <span
                    key={color}
                    style={{
                      width: 14,
                      height: 14,
                      borderRadius: 3,
                      background: color,
                      border: '1px solid var(--border)',
                    }}
                  />
                ))}
              </span>
              <strong style={{ fontSize: 13 }}>{template.name}</strong>
              <span style={{ fontSize: 11, color: 'var(--text-muted)', lineHeight: 1.45 }}>
                {template.description[locale]}
              </span>
            </button>
          );
        })}
      </div>
    </div>
  );
}

const card: CSSProperties = {
  display: 'grid',
  gap: 5,
  justifyItems: 'start',
  textAlign: 'left',
  border: '1px solid var(--border)',
  borderRadius: 8,
  padding: '9px 10px',
  cursor: 'pointer',
  color: 'var(--text)',
  background: 'var(--surface)',
};
