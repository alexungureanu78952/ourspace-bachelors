'use client';

import type { Publication, PublicationAudit } from './api';
import { ghostBtn } from '@/shared/components/styles';
import { dateLocaleMap, useTranslation } from '@/shared/i18n';

export function PublicationHistory({
  history,
  publication,
  onRestore,
}: {
  history: PublicationAudit[];
  publication: Publication | null;
  onRestore: (item: PublicationAudit) => void;
}) {
  const { t, locale } = useTranslation();
  const p = t.profile;
  if (history.length === 0) {
    return <p style={{ color: 'var(--text-muted)', fontSize: 13 }}>{p.historyEmpty}</p>;
  }
  return (
    <div style={{ display: 'grid', gap: 8 }}>
      {history.map((item) => {
        const current = item.newArtifactId === publication?.artifactId;
        return (
          <div
            key={item.id}
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              gap: 10,
              flexWrap: 'wrap',
              padding: '8px 10px',
              border: '1px solid var(--border)',
              borderRadius: 8,
              background: current ? 'var(--surface-2)' : 'transparent',
            }}
          >
            <div style={{ minWidth: 0 }}>
              <strong style={{ fontSize: 13, textTransform: 'capitalize' }}>{item.action}</strong>
              <span style={{ color: 'var(--text-muted)', fontSize: 12 }}>
                {' '}
                · v{item.publicationVersion} ·{' '}
                {new Date(item.createdAt).toLocaleString(dateLocaleMap[locale])}
              </span>
              <span
                style={{
                  display: 'block',
                  color: 'var(--text-muted)',
                  fontSize: 11,
                }}
              >
                {item.newArtifactId
                  ? item.newArtifactId.slice(0, 8) +
                    (item.newArtifactCreatedAt
                      ? ` · built ${new Date(item.newArtifactCreatedAt).toLocaleString(
                          dateLocaleMap[locale],
                        )}`
                      : '') +
                    (item.newArtifactPurged ? ' · ' + p.cold : '')
                  : '—'}
              </span>
            </div>
            {current ? (
              <span style={{ color: 'var(--text-muted)', fontSize: 12 }}>{p.currentVersion}</span>
            ) : item.newArtifactId ? (
              <button
                onClick={() => onRestore(item)}
                style={ghostBtn}
                title={item.newArtifactPurged ? p.coldHint : undefined}
              >
                {p.restore}
              </button>
            ) : null}
          </div>
        );
      })}
    </div>
  );
}
