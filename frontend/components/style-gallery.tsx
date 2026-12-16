'use client';

import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { compileDocument } from '../../runtime/document/src/compile.js';
import { renderProfile } from '../../runtime/renderer/src/render.js';
import {
  TEMPLATES,
  buildTemplateDocument,
  catalogFromContent,
  getTemplate,
} from '../../runtime/document/src/templates.js';
import type { ProfileContent } from '../lib/api';
import { useTranslation } from '../lib/i18n';
import { TemplatePicker } from './generation';
import { accentBtn } from './shared';

export function StyleGallery({
  content,
  selectedId,
  onSelect,
  onApply,
}: {
  content: ProfileContent;
  selectedId: string;
  onSelect: (id: string) => void;
  onApply: (id: string) => void;
}) {
  const { t, locale } = useTranslation();
  const template = getTemplate(selectedId) ?? TEMPLATES[0]!;
  const compiled = useMemo(
    () =>
      compileDocument(
        buildTemplateDocument(template, catalogFromContent(content), template.defaultTheme),
      ),
    [content, template],
  );
  // The artifact paints html/body for a full-bleed page; the inline preview must not do that.
  const previewCss = useMemo(
    () => compiled.css.replace(/html,\s*body\s*\{[^{}]*\}\s*/g, ''),
    [compiled.css],
  );

  return (
    <div className="os-style-gallery">
      <div style={{ minWidth: 0 }}>
        <TemplatePicker
          selectedId={selectedId}
          onPick={onSelect}
          hint={t.generation.templateApplyHint}
        />
      </div>
      <aside className="os-style-gallery-preview" aria-label={t.generation.preview}>
        <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>{t.generation.preview}</span>
        <h4 style={{ fontSize: 18, marginTop: 3 }}>{template.name}</h4>
        <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 3 }}>
          {template.era} · {t.generation.filters[template.category]}
        </p>
        <p style={{ fontSize: 12, color: 'var(--text-muted)', lineHeight: 1.5, marginTop: 7 }}>
          {template.description[locale]}
        </p>
        <PreviewSurface css={previewCss} background={template.defaultTheme.palette.background}>
          {renderProfile(compiled.tree, content, '/bff')}
        </PreviewSurface>
        <button
          type="button"
          onClick={() => onApply(template.id)}
          style={{ ...accentBtn, marginTop: 12, width: '100%' }}
        >
          {t.generation.useTemplate}
        </button>
      </aside>
    </div>
  );
}

// Compiled documents use fixed .os-* selectors, so the gallery preview lives in a shadow root.
// Otherwise its stylesheet and the editor's own preview would overwrite each other.
function PreviewSurface({
  css,
  background,
  children,
}: {
  css: string;
  background: string;
  children: ReactNode;
}) {
  const host = useRef<HTMLDivElement>(null);
  const [shadow, setShadow] = useState<ShadowRoot | null>(null);

  useEffect(() => {
    const element = host.current;
    if (!element) return;
    setShadow(element.shadowRoot ?? element.attachShadow({ mode: 'open' }));
  }, []);

  return (
    <div
      ref={host}
      data-style-preview=""
      style={{
        minHeight: 360,
        maxHeight: 520,
        overflow: 'auto',
        marginTop: 10,
        background,
        border: '1px solid var(--border)',
        borderRadius: 10,
      }}
    >
      {shadow &&
        createPortal(
          <>
            <style>{css}</style>
            {children}
          </>,
          shadow,
        )}
    </div>
  );
}
