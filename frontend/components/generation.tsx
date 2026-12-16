'use client';

import { useId, useMemo, useState, type CSSProperties } from 'react';
import { FONT_CATALOG, FONT_STACKS } from '../../runtime/document/src/catalog.js';
import { backgroundValue as compiledBackground } from '../../runtime/document/src/compile.js';
import type { Theme } from '../../runtime/document/src/schema.js';
import type { DividerRecipe } from '../../runtime/document/src/style-catalog.js';
import type { TemplateCategory } from '../../runtime/document/src/templates.js';
import { TEMPLATES } from '../../runtime/document/src/templates.js';
import type { GenerationMode } from '../lib/api';
import { useTranslation } from '../lib/i18n';
import { input, label } from './shared';

const MODES: readonly GenerationMode[] = ['plan', 'document', 'theme', 'ranked', 'repair'];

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
  const selectId = useId();
  const unavailable = mode === 'repair' && !canRepair;
  return (
    <div>
      <label htmlFor={selectId} style={{ ...label, marginBottom: 4 }}>
        {t.generation.modeLabel}
      </label>
      <select
        id={selectId}
        aria-label={t.generation.modeLabel}
        value={mode}
        onChange={(event) => onChange(event.target.value as GenerationMode)}
        style={{ ...input, width: '100%' }}
      >
        {MODES.map((choice) => (
          <option key={choice} value={choice} disabled={choice === 'repair' && !canRepair}>
            {t.generation.modes[choice]}
          </option>
        ))}
      </select>
      <p aria-live="polite" style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 7 }}>
        {unavailable ? t.generation.repairUnavailable : t.generation.hints[mode]}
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
  const filterId = useId();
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
        <div style={{ minWidth: 'min(100%, 180px)', flex: 1 }}>
          <label htmlFor={searchId} style={filterLabel}>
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
        <div style={{ minWidth: 128 }}>
          <label htmlFor={filterId} style={filterLabel}>
            {t.generation.templateFilter}
          </label>
          <select
            id={filterId}
            aria-label={t.generation.templateFilter}
            value={filter}
            onChange={(event) => setFilter(event.target.value as TemplateFilter)}
            style={{ ...input, width: '100%', padding: '7px 9px', fontSize: 12 }}
          >
            {FILTERS.map((choice) => (
              <option key={choice} value={choice}>
                {t.generation.filters[choice]}
              </option>
            ))}
          </select>
        </div>
      </div>
      <p aria-live="polite" style={{ fontSize: 11, color: 'var(--text-muted)', margin: '8px 0' }}>
        {t.generation.templateResults.replace('{count}', String(visible.length))}
      </p>
      {visible.length === 0 ? (
        <p style={emptyCatalog}>{t.generation.noMatchingTemplates}</p>
      ) : (
        <div className="os-template-grid" style={catalogGrid}>
          {visible.map((template) => {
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
                  boxShadow: selected ? '0 0 0 1px var(--accent)' : 'none',
                }}
              >
                <TemplatePreview
                  theme={template.defaultTheme}
                  divider={template.composition.divider}
                />
                <strong style={{ fontSize: 13 }}>{template.name}</strong>
                <span style={{ fontSize: 11, color: 'var(--text-muted)', lineHeight: 1.35 }}>
                  {template.era} · {t.generation.filters[template.category]}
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
  return compiledBackground(theme.background, theme.palette.background);
}

const catalogControls: CSSProperties = {
  display: 'flex',
  gap: 8,
  alignItems: 'end',
  flexWrap: 'wrap',
};

const filterLabel: CSSProperties = {
  display: 'block',
  fontSize: 11,
  color: 'var(--text-muted)',
  marginBottom: 4,
};

const catalogGrid: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fill, minmax(145px, 1fr))',
  gap: 9,
};

const preview: CSSProperties = {
  width: '100%',
  minHeight: 84,
  padding: 10,
  border: '1px solid var(--border)',
  borderRadius: 7,
  display: 'flex',
  flexDirection: 'column',
  alignItems: 'center',
  justifyContent: 'center',
  gap: 7,
  overflow: 'hidden',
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
