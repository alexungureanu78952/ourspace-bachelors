'use client';

import type { CurrentPage } from './api';
import type { PreviewTarget } from './useProfileData';
import { accentBtn, ghostBtn } from '@/shared/components/styles';
import { dateLocaleMap, useTranslation } from '@/shared/i18n';
import { heading, panel } from './styles';

export function PreviewSection({
  activePreview,
  previewTarget,
  previewLoading,
  latestRevisionId,
  page,
  onBackToCurrent,
  onRefresh,
  onRebuild,
  onOpenEditor,
}: {
  activePreview: {
    artifactId: string;
    version: number | null;
    builtAt: string | null;
    url: string;
  } | null;
  previewTarget: PreviewTarget | null;
  previewLoading: boolean;
  latestRevisionId: string | null;
  page: CurrentPage | null;
  onBackToCurrent: () => void;
  onRefresh: () => void;
  onRebuild: () => void;
  onOpenEditor: () => void;
}) {
  const { t, locale } = useTranslation();
  const p = t.profile;
  return (
    <section style={panel}>
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          gap: 10,
          alignItems: 'center',
          flexWrap: 'wrap',
          marginBottom: 12,
        }}
      >
        <h2 style={heading}>{p.yourPage}</h2>
        {activePreview && (
          <span
            style={{
              color: 'var(--text-muted)',
              fontSize: 12,
              display: 'flex',
              alignItems: 'center',
              gap: 8,
              flexWrap: 'wrap',
            }}
          >
            {previewTarget?.version != null ? (
              <>
                {p.previewing} v{previewTarget.version}
                {previewTarget.builtAt
                  ? ' · ' + new Date(previewTarget.builtAt).toLocaleString(dateLocaleMap[locale])
                  : ''}
                <button onClick={onBackToCurrent} style={ghostBtn}>
                  {p.backToCurrent}
                </button>
              </>
            ) : (
              <>
                {p.lastBuilt}{' '}
                {activePreview.builtAt
                  ? new Date(activePreview.builtAt).toLocaleString(dateLocaleMap[locale])
                  : ''}
              </>
            )}
            <button onClick={onRefresh} style={ghostBtn}>
              {p.refresh}
            </button>
            <a href={activePreview.url} target="_blank" rel="noreferrer">
              {p.viewFull}
            </a>
          </span>
        )}
      </div>

      {activePreview ? (
        <>
          <iframe
            key={activePreview.artifactId + activePreview.url}
            title={p.yourPage}
            sandbox="allow-scripts allow-popups allow-popups-to-escape-sandbox"
            src={activePreview.url}
            className="os-preview-frame"
          />
          <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 8 }}>
            {previewLoading ? p.previewLoading : p.privatePreview}
          </p>
          {!previewTarget && latestRevisionId && page && latestRevisionId !== page.revisionId && (
            <p
              role="status"
              style={{
                color: 'var(--text-muted)',
                fontSize: 13,
                marginTop: 6,
                display: 'flex',
                gap: 8,
                alignItems: 'center',
                flexWrap: 'wrap',
              }}
            >
              {p.draftNewer}
              <button onClick={onRebuild} style={ghostBtn}>
                {p.rebuild}
              </button>
            </p>
          )}
        </>
      ) : (
        <div
          style={{
            border: '1px dashed var(--border)',
            borderRadius: 12,
            padding: '56px 24px',
            textAlign: 'center',
            display: 'flex',
            flexDirection: 'column',
            alignItems: 'center',
            gap: 10,
          }}
        >
          <h3 style={{ fontSize: 18, fontWeight: 700 }}>{p.emptyTitle}</h3>
          <p style={{ color: 'var(--text-muted)', fontSize: 14, maxWidth: 460 }}>{p.emptyBody}</p>
          <button onClick={onOpenEditor} style={accentBtn}>
            {p.openEditor}
          </button>
        </div>
      )}
    </section>
  );
}
