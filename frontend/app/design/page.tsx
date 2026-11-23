'use client';

import { useEffect, useState, type CSSProperties } from 'react';
import { useRouter } from 'next/navigation';
import { getLatestRevision, getMyProfile, type Profile, type Revision } from '../../lib/api';
import {
  useAuth,
  Shell,
  Spinner,
  ErrorBanner,
  accentBtn,
  ghostBtn,
  label,
} from '../../components/shared';
import { useTranslation, dateLocaleMap } from '../../lib/i18n';

export default function DesignPage() {
  const auth = useAuth();
  const router = useRouter();
  const { t, locale } = useTranslation();
  const d = t.design;
  const [state, setState] = useState<
    { profile: Profile; revision: Revision | null } | null | undefined
  >(undefined);
  const [error, setError] = useState('');
  const [copied, setCopied] = useState('');

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    (async () => {
      const profile = await getMyProfile();
      if (!profile) {
        router.replace('/create');
        return;
      }
      setState({ profile, revision: await getLatestRevision(profile.id) });
    })().catch((caught) => {
      setError(caught instanceof Error ? caught.message : d.fallbackError);
      setState(null);
    });
  }, [auth.kind, router, d.fallbackError]);

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (state === undefined) return <Spinner />;
  if (state === null) return <ErrorBanner message={error || d.fallbackError} />;

  const { revision } = state;
  const manifest = revision?.source.manifest ?? {};
  const files = Object.entries(revision?.source.files ?? {}).map(([name, value]) => ({
    name,
    value: pretty(name, value),
  }));

  async function copy(name: string, value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(name);
      window.setTimeout(() => setCopied(''), 1500);
    } catch {
      setCopied('');
    }
  }

  return (
    <Shell user={auth.user} wide>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
          <div>
            <h2 style={{ fontSize: 26, fontWeight: 800 }}>Page source</h2>
            <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4, maxWidth: 680 }}>
              {d.readonly}
            </p>
          </div>
          <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            <button onClick={() => router.push('/editor')} style={accentBtn}>
              {d.openEditor}
            </button>
            <button onClick={() => router.push('/profile')} style={ghostBtn}>
              {d.back}
            </button>
          </div>
        </div>

        {!revision ? (
          <section style={panel}>
            <p style={{ color: 'var(--text-muted)', fontSize: 14 }}>{d.empty}</p>
          </section>
        ) : (
          <>
            <section style={panel}>
              <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 10 }}>{d.manifest}</h3>
              <dl style={manifestGrid}>
                <div>
                  <dt style={label}>{d.revision}</dt>
                  <dd style={value}>{revision.id}</dd>
                </div>
                <div>
                  <dt style={label}>{d.authoring}</dt>
                  <dd style={value}>{manifest.authoring ?? 'code'}</dd>
                </div>
                {Object.entries(manifest)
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
            </section>

            {files.map((file) => (
              <section key={file.name} style={panel}>
                <div
                  style={{
                    display: 'flex',
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    gap: 8,
                    marginBottom: 8,
                  }}
                >
                  <h3 style={{ fontSize: 15, fontWeight: 700 }}>{file.name}</h3>
                  <button onClick={() => void copy(file.name, file.value)} style={ghostBtn}>
                    {copied === file.name ? d.copied : d.copy}
                  </button>
                </div>
                <pre style={code}>{file.value}</pre>
              </section>
            ))}
          </>
        )}
      </div>
    </Shell>
  );
}

function pretty(name: string, value: string): string {
  if (!name.endsWith('.json')) return value;
  try {
    return JSON.stringify(JSON.parse(value) as unknown, null, 2);
  } catch {
    return value;
  }
}

const panel: CSSProperties = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 14,
  padding: '18px 22px',
};

const manifestGrid: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))',
  gap: 12,
  margin: 0,
};

const value: CSSProperties = {
  margin: '2px 0 0',
  fontSize: 13,
  overflowWrap: 'anywhere',
};

const code: CSSProperties = {
  margin: 0,
  maxHeight: 640,
  overflow: 'auto',
  fontFamily: 'ui-monospace, SFMono-Regular, Menlo, Consolas, monospace',
  fontSize: 13,
  lineHeight: 1.55,
  padding: 14,
  background: 'var(--surface-2)',
  color: 'var(--text)',
  border: '1px solid var(--border)',
  borderRadius: 10,
  tabSize: 2,
  whiteSpace: 'pre-wrap',
};
