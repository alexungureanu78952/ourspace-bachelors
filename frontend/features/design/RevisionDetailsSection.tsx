'use client';

import type { Revision, SourceFiles } from '@/shared/api/types';
import { ghostBtn, label } from '@/shared/components/styles';
import { dateLocaleMap, useTranslation } from '@/shared/i18n';
import type { Authoring } from './model';
import { manifestGrid, panel, value } from './styles';

export function RevisionDetailsSection({
  revision,
  authoring,
  documentText,
  files,
  copied,
  onCopy,
}: {
  revision: Revision;
  authoring: Authoring;
  documentText: string;
  files: SourceFiles;
  copied: string;
  onCopy: (name: string, value: string) => void;
}) {
  const { t, locale } = useTranslation();
  const d = t.design;
  return (
    <section style={panel}>
      <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 4 }}>{d.privateDetails}</h3>
      <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 12 }}>{d.privateNote}</p>
      <dl style={manifestGrid}>
        <div>
          <dt style={label}>{d.revision}</dt>
          <dd style={value}>{revision.id}</dd>
        </div>
        <div>
          <dt style={label}>{d.authoring}</dt>
          <dd style={value}>{revision.source.manifest.authoring ?? 'code'}</dd>
        </div>
        {Object.entries(revision.source.manifest)
          .filter(([key]) => key !== 'authoring')
          .map(([key, item]) => (
            <div key={key}>
              <dt style={label}>{key}</dt>
              <dd style={value}>{item}</dd>
            </div>
          ))}
        <div>
          <dt style={label}>Created</dt>
          <dd style={value}>
            {new Date(revision.createdAt).toLocaleString(dateLocaleMap[locale])}
          </dd>
        </div>
      </dl>
      <div style={{ display: 'flex', gap: 8, marginTop: 12, flexWrap: 'wrap' }}>
        {authoring === 'document' ? (
          <button onClick={() => onCopy('profile.json', documentText)} style={ghostBtn}>
            {copied === 'profile.json' ? d.copied : d.copy}
          </button>
        ) : (
          Object.entries(files).map(([name, content]) => (
            <button key={name} onClick={() => onCopy(name, content)} style={ghostBtn}>
              {copied === name ? d.copied : `${d.copy} ${name}`}
            </button>
          ))
        )}
      </div>
    </section>
  );
}
