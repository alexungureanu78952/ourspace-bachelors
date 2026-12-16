'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useMemo, useState, type CSSProperties } from 'react';
import { compileDocument } from '../../../runtime/document/src/compile.js';
import { renderProfile } from '../../../runtime/renderer/src/render.js';
import {
  TEMPLATES,
  buildTemplateDocument,
  catalogFromContent,
  getTemplate,
} from '../../../runtime/document/src/templates.js';
import { TemplatePicker } from '../../components/generation';
import { ErrorBanner, Shell, Spinner, accentBtn, useAuth } from '../../components/shared';
import { getMyProfile, getProfileContent, type ProfileContent } from '../../lib/api';
import { useTranslation } from '../../lib/i18n';

export default function GalleryPage() {
  const auth = useAuth();
  const router = useRouter();
  const { t, locale } = useTranslation();
  const [content, setContent] = useState<ProfileContent | null | undefined>(undefined);
  const [selectedId, setSelectedId] = useState('minimal');

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    (async () => {
      const profile = await getMyProfile();
      if (!profile) {
        router.replace('/create');
        return;
      }
      const loaded = await getProfileContent(profile.id);
      setContent(loaded.content);
    })().catch(() => setContent(null));
  }, [auth.kind, router]);

  const template = getTemplate(selectedId) ?? TEMPLATES[0]!;
  const previewDocument = useMemo(
    () =>
      content
        ? buildTemplateDocument(template, catalogFromContent(content), template.defaultTheme)
        : null,
    [content, template],
  );
  const compiled = useMemo(
    () => (previewDocument ? compileDocument(previewDocument) : null),
    [previewDocument],
  );
  const previewCss = useMemo(
    () => compiled?.css.replace(/html,\s*body\s*\{[^{}]*\}\s*/g, '') ?? '',
    [compiled],
  );

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (content === undefined) return <Spinner />;
  if (content === null) return <ErrorBanner message={t.gallery.loadError} />;

  return (
    <Shell user={auth.user} wide>
      <div style={{ marginBottom: 22 }}>
        <h2 style={{ fontSize: 28, fontWeight: 800 }}>{t.gallery.title}</h2>
        <p
          style={{
            color: 'var(--text-muted)',
            fontSize: 14,
            lineHeight: 1.55,
            marginTop: 6,
            maxWidth: 800,
          }}
        >
          {t.gallery.subtitle}
        </p>
      </div>

      <div className="os-gallery-grid">
        <section aria-label={t.generation.templates} style={catalogPanel}>
          <TemplatePicker selectedId={selectedId} onPick={setSelectedId} hint={null} />
        </section>

        <aside aria-label={t.gallery.preview} className="os-gallery-preview" style={previewPanel}>
          <div style={{ marginBottom: 12 }}>
            <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>{t.gallery.preview}</span>
            <h3 style={{ fontSize: 21, marginTop: 3 }}>{template.name}</h3>
            <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 4 }}>
              {template.era} · {t.generation.filters[template.category]}
            </p>
            <p style={{ fontSize: 13, color: 'var(--text-muted)', lineHeight: 1.5, marginTop: 8 }}>
              {template.description[locale]}
            </p>
          </div>
          <style>{previewCss}</style>
          <div
            style={{
              minHeight: 420,
              background: template.defaultTheme.palette.background,
              border: '1px solid var(--border)',
              borderRadius: 10,
              overflow: 'hidden',
            }}
          >
            {compiled && content && renderProfile(compiled.tree, content, '/bff')}
          </div>
          <Link href={`/editor?style=${template.id}`} style={{ ...accentBtn, marginTop: 14 }}>
            {t.gallery.customize}
          </Link>
        </aside>
      </div>
    </Shell>
  );
}

const catalogPanel: CSSProperties = {
  minWidth: 0,
};

const previewPanel: CSSProperties = {
  minWidth: 0,
  padding: 18,
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  boxShadow: 'var(--shadow-soft)',
};
