'use client';

import { TEMPLATES, getTemplate } from '../../../runtime/document/src/templates.js';
import { useTranslation } from '@/shared/i18n';
import { TemplatePicker } from './TemplatePicker';

export function StyleGallery({
  selectedId,
  onSelect,
}: {
  selectedId: string;
  onSelect: (id: string) => void;
}) {
  const { t, locale } = useTranslation();
  const template = getTemplate(selectedId) ?? TEMPLATES[0]!;
  return (
    <div className="os-style-gallery">
      <div className="os-style-gallery-selected">
        <div>
          <h4 style={{ fontSize: 16 }}>{template.name}</h4>
          <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 2 }}>
            {template.era} — {t.generation.filters[template.category]}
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
      </div>
      <TemplatePicker selectedId={selectedId} onPick={onSelect} hint={t.generation.templateHint} />
    </div>
  );
}
