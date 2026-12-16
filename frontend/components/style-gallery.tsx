'use client';

import { TEMPLATES, getTemplate } from '../../runtime/document/src/templates.js';
import { useTranslation } from '../lib/i18n';
import { TemplatePicker } from './generation';
import { accentBtn } from './shared';

export function StyleGallery({
  selectedId,
  onSelect,
  onApply,
}: {
  selectedId: string;
  onSelect: (id: string) => void;
  onApply: (id: string) => void;
}) {
  const { t, locale } = useTranslation();
  const template = getTemplate(selectedId) ?? TEMPLATES[0]!;
  return (
    <div className="os-style-gallery">
      <div className="os-style-gallery-selected">
        <div>
          <h4 style={{ fontSize: 16 }}>{template.name}</h4>
          <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 2 }}>
            {template.era} · {t.generation.filters[template.category]}
          </p>
          <p
            style={{
              fontSize: 12,
              color: 'var(--text-muted)',
              lineHeight: 1.5,
              marginTop: 6,
            }}
          >
            {template.description[locale]}
          </p>
        </div>
        <button
          type="button"
          onClick={() => onApply(template.id)}
          style={{ ...accentBtn, whiteSpace: 'nowrap' }}
        >
          {t.generation.applyTemplate}
        </button>
      </div>
      <TemplatePicker selectedId={selectedId} onPick={onSelect} hint={t.generation.templateHint} />
    </div>
  );
}
