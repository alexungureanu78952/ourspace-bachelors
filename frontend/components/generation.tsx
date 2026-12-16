'use client';

import { useId, useMemo, useState, type CSSProperties } from 'react';
import { FONT_CATALOG, FONT_STACKS } from '../../runtime/document/src/catalog.js';
import type { Theme } from '../../runtime/document/src/schema.js';
import type { DividerRecipe } from '../../runtime/document/src/style-catalog.js';
import type { TemplateCategory } from '../../runtime/document/src/templates.js';
import { TEMPLATES } from '../../runtime/document/src/templates.js';
import type { GenerationMode } from '../lib/api';
import { useTranslation } from '../lib/i18n';
import { ghostBtn, input } from './shared';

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
          <div
            role="group"
            aria-label={t.generation.strategy}
            style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 4 }}
          >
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
                  {strategy === 'plan' && (
                    <span style={{ ...badge, marginLeft: 6 }}>{t.generation.recommended}</span>
                  )}
                </button>
              );
            })}
          </div>
        </div>
      )}
      <p aria-live="polite" style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 7 }}>
        {hint}
      </p>
    </div>
  );
}

type TemplateFilter = 'trending' | 'all' | TemplateCategory;
const FILTERS: readonly TemplateFilter[] = [
  'trending',
  'all',
  'core',
  'retro',
  'modern',
  'seasonal',
];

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
  const [filter, setFilter] = useState<TemplateFilter>('trending');
  const [query, setQuery] = useState('');
  const searchId = useId();
  const text = hint === undefined ? t.generation.templateHint : hint;
  const visible = useMemo(() => {
    const normalized = query.trim().toLocaleLowerCase();
    return TEMPLATES.filter((template) => {
      if (filter === 'trending' && !template.trending) return false;
      if (filter !== 'trending' && filter !== 'all' && template.category !== filter) return false;
      if (!normalized) return true;
      const typography = template.defaultTheme.typography;
      const haystack = [
        template.id,
        template.name,
        template.era,
        template.description[locale],
        ...template.tags,
        FONT_CATALOG[typography.headingFont].name,
        FONT_CATALOG[typography.bodyFont].name,
      ]
        .join(' ')
        .toLocaleLowerCase();
      return haystack.includes(normalized);
    }).sort((left, right) => {
      if (filter !== 'trending') return 0;
      if (left.category === right.category) return 0;
      if (left.category === 'seasonal') return -1;
      if (right.category === 'seasonal') return 1;
      return 0;
    });
  }, [filter, locale, query]);

  return (
    <div>
      {text && <p style={{ fontSize: 12, color: 'var(--text-muted)', marginBottom: 9 }}>{text}</p>}
      <div style={catalogControls}>
        <div style={{ minWidth: 'min(100%, 210px)', flex: 1 }}>
          <label htmlFor={searchId} style={{ display: 'block', fontSize: 11, marginBottom: 4 }}>
            {t.generation.templateSearch}
          </label>
          <input
            id={searchId}
            type="search"
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder={t.generation.templateSearchPlaceholder}
            style={{ ...input, width: '100%', padding: '7px 10px', fontSize: 12 }}
          />
        </div>
        <div
          role="group"
          aria-label={t.generation.templateFilter}
          style={{ display: 'flex', gap: 5, flexWrap: 'wrap', alignItems: 'end' }}
        >
          {FILTERS.map((choice) => {
            const selected = filter === choice;
            return (
              <button
                key={choice}
                type="button"
                aria-pressed={selected}
                onClick={() => setFilter(choice)}
                style={{
                  ...ghostBtn,
                  padding: '5px 8px',
                  fontSize: 11,
                  color: selected ? 'var(--accent)' : 'var(--text-muted)',
                  borderColor: selected ? 'var(--accent)' : 'var(--border)',
                  background: selected ? 'var(--accent-soft)' : 'transparent',
                }}
              >
                {t.generation.filters[choice]}
              </button>
            );
          })}
        </div>
      </div>
      <p aria-live="polite" style={{ fontSize: 11, color: 'var(--text-muted)', margin: '8px 0' }}>
        {t.generation.templateResults.replace('{count}', String(visible.length))}
      </p>
      {visible.length === 0 ? (
        <p style={emptyCatalog}>{t.generation.noMatchingTemplates}</p>
      ) : (
        <div style={catalogGrid}>
          {visible.map((template) => {
            const selected = selectedId === template.id;
            const typography = template.defaultTheme.typography;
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
                  boxShadow: selected ? '0 0 0 1px var(--accent)' : 'none',
                }}
              >
                <TemplatePreview
                  theme={template.defaultTheme}
                  divider={template.composition.divider}
                />
                <span style={{ display: 'flex', gap: 5, flexWrap: 'wrap', alignItems: 'center' }}>
                  <span style={badge}>{t.generation.filters[template.category]}</span>
                  <span style={{ fontSize: 10, color: 'var(--text-muted)' }}>{template.era}</span>
                  {template.trending && (
                    <span style={badge}>★ {t.generation.filters.trending}</span>
                  )}
                </span>
                <strong style={{ fontSize: 13 }}>{template.name}</strong>
                <span style={{ fontSize: 11, color: 'var(--text-muted)', lineHeight: 1.45 }}>
                  {template.description[locale]}
                </span>
                <span style={{ fontSize: 10, color: 'var(--text-muted)', lineHeight: 1.4 }}>
                  {FONT_CATALOG[typography.headingFont].name} ·{' '}
                  {template.composition.contentSurface}
                  {template.composition.divider
                    ? ` · ${template.composition.divider.type}/${template.composition.divider.surface}`
                    : ` · ${t.generation.noDivider}`}
                </span>
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}

function TemplatePreview({ theme, divider }: { theme: Theme; divider: DividerRecipe | null }) {
  const { palette, typography, shape } = theme;
  return (
    <span
      aria-hidden="true"
      style={{
        ...preview,
        background: backgroundValue(theme),
        color: palette.text,
        fontFamily: FONT_STACKS[typography.bodyFont],
      }}
    >
      <span
        style={{
          fontFamily: FONT_STACKS[typography.headingFont],
          fontSize: 15,
          fontWeight: typography.headingWeight,
          letterSpacing:
            typography.letterSpacing === 'wide'
              ? '0.06em'
              : typography.letterSpacing === 'tight'
                ? '-0.03em'
                : 'normal',
          textTransform: typography.headingCase,
          lineHeight: 1.1,
        }}
      >
        Aa
      </span>
      <span
        style={{
          display: 'grid',
          gap: 3,
          width: '82%',
          padding: 7,
          background: palette.surface,
          border: `${Math.max(1, Math.min(shape.borderWidth, 2))}px ${shape.borderStyle} ${palette.border}`,
          borderRadius: Math.min(shape.radius, 10),
          boxShadow:
            theme.shadow === 'none'
              ? 'none'
              : theme.shadow === 'soft'
                ? '0 3px 8px rgba(0,0,0,.16)'
                : '3px 4px 0 rgba(0,0,0,.3)',
        }}
      >
        <span style={{ width: '78%', height: 3, background: palette.text, opacity: 0.75 }} />
        <span style={{ width: '55%', height: 3, background: palette.mutedText, opacity: 0.65 }} />
      </span>
      <DividerPreview divider={divider} theme={theme} />
    </span>
  );
}

function DividerPreview({ divider, theme }: { divider: DividerRecipe | null; theme: Theme }) {
  if (!divider || divider.type === 'space') return <span style={{ height: 4 }} />;
  if (divider.type === 'dots') {
    return (
      <span style={{ display: 'flex', justifyContent: 'center', gap: 4, minHeight: 5 }}>
        {[0, 1, 2].map((dot) => (
          <span
            key={dot}
            style={{
              width: 5,
              height: 5,
              borderRadius: '50%',
              background:
                divider.surface === 'accent' ? theme.palette.accentText : theme.palette.accent,
            }}
          />
        ))}
      </span>
    );
  }
  return (
    <span
      style={{
        width: '70%',
        height: divider.surface === 'plain' ? 2 : 5,
        background:
          divider.surface === 'accent'
            ? theme.palette.accent
            : divider.surface === 'card'
              ? theme.palette.surface
              : theme.palette.border,
        border: divider.surface === 'outlined' ? `1px solid ${theme.palette.border}` : undefined,
        borderRadius: Math.min(theme.shape.radius, 5),
      }}
    />
  );
}

function backgroundValue(theme: Theme): string {
  if (theme.background.kind === 'solid') return theme.palette.background;
  const stops = theme.background.stops.map((stop) => `${stop.color} ${stop.at}%`).join(', ');
  return theme.background.kind === 'linear'
    ? `linear-gradient(${theme.background.angle}deg, ${stops})`
    : `radial-gradient(circle at 50% 0%, ${stops})`;
}

const catalogControls: CSSProperties = {
  display: 'flex',
  gap: 10,
  alignItems: 'end',
  flexWrap: 'wrap',
};

const catalogGrid: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fill, minmax(185px, 1fr))',
  gap: 10,
};

const preview: CSSProperties = {
  width: '100%',
  minHeight: 92,
  padding: 12,
  border: '1px solid var(--border)',
  borderRadius: 7,
  display: 'flex',
  flexDirection: 'column',
  alignItems: 'center',
  justifyContent: 'center',
  gap: 8,
  overflow: 'hidden',
};

const badge: CSSProperties = {
  display: 'inline-block',
  width: 'fit-content',
  padding: '1px 5px',
  border: '1px solid var(--border)',
  borderRadius: 999,
  color: 'var(--text-muted)',
  background: 'var(--surface)',
  fontSize: 10,
  fontWeight: 600,
  lineHeight: 1.5,
};

const emptyCatalog: CSSProperties = {
  padding: '18px 12px',
  border: '1px dashed var(--border)',
  borderRadius: 8,
  color: 'var(--text-muted)',
  fontSize: 12,
  textAlign: 'center',
};

const card: CSSProperties = {
  display: 'grid',
  gap: 6,
  justifyItems: 'start',
  textAlign: 'left',
  border: '1px solid var(--border)',
  borderRadius: 10,
  padding: 9,
  cursor: 'pointer',
  color: 'var(--text)',
  background: 'var(--surface)',
};
