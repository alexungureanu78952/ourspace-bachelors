'use client';

import type { ReactNode } from 'react';
import type { ProfileDocument } from '../../../runtime/document/src/schema.js';
import { ErrorBanner } from '@/shared/components/ErrorBanner';
import { useTranslation } from '@/shared/i18n';
import type { EditorTab, compileSafely } from './model';
import { heading, hint, panel } from './styles';

export function EditorPreview({
  tab,
  galleryTemplateName,
  shown,
  preview,
  previewCss,
  shownTheme,
  previewUrl,
}: {
  tab: EditorTab;
  galleryTemplateName: string;
  shown: ReturnType<typeof compileSafely>;
  preview: ReactNode | null;
  previewCss: string;
  shownTheme: ProfileDocument['theme'];
  previewUrl: string | null;
}) {
  const { t } = useTranslation();
  const e = t.editor;
  return (
    <section aria-label={e.preview} style={{ ...panel, minWidth: 0 }}>
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 8,
          flexWrap: 'wrap',
          marginBottom: 10,
        }}
      >
        <h3 style={{ ...heading, marginBottom: 0 }}>
          {tab === 'styles' ? t.generation.preview : e.preview}
        </h3>
        {tab === 'styles' && (
          <span style={{ fontSize: 12, color: 'var(--text-muted)' }}>{galleryTemplateName}</span>
        )}
      </div>
      {tab === 'styles' && <p style={{ ...hint, marginTop: -4 }}>{e.stylePreviewNote}</p>}
      {shown.error && <ErrorBanner message={shown.error} />}
      {!shown.error && shown.tree && (
        <>
          <style>{previewCss}</style>
          <div
            style={{
              background: shownTheme.palette.background,
              borderRadius: 10,
              overflow: 'hidden',
            }}
          >
            {preview ?? <p style={{ padding: 16 }}>{e.previewEmpty}</p>}
          </div>
        </>
      )}
      {previewUrl && (
        <p style={{ marginTop: 10, fontSize: 12 }}>
          <a href={previewUrl} target="_blank" rel="noreferrer">
            {e.openBuiltPage}
          </a>
        </p>
      )}
    </section>
  );
}
