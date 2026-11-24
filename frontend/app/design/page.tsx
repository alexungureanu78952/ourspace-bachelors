'use client';

import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { useRouter } from 'next/navigation';
import {
  createDocumentRevision,
  createPreview,
  createRevision,
  getBuild,
  getLatestRevision,
  getMyProfile,
  startBuild,
  type BuildJob,
  type Profile,
  type Revision,
  type SourceFiles,
} from '../../lib/api';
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
import { documentSchema } from '../../../runtime/document/src/schema.js';

const POLL_MS = 1000;
const POLL_LIMIT = 120;

type Authoring = 'document' | 'code';

export default function DesignPage() {
  const auth = useAuth();
  const router = useRouter();
  const { t, locale } = useTranslation();
  const d = t.design;
  const [profile, setProfile] = useState<Profile | null | undefined>(undefined);
  const [revision, setRevision] = useState<Revision | null>(null);
  const [authoring, setAuthoring] = useState<Authoring>('document');
  const [documentText, setDocumentText] = useState('');
  const [files, setFiles] = useState<SourceFiles>({ 'Profile.tsx': '', 'styles.css': '' });
  const [busy, setBusy] = useState(false);
  const [job, setJob] = useState<BuildJob | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [copied, setCopied] = useState('');
  const cancelled = useRef(false);

  useEffect(
    () => () => {
      cancelled.current = true;
    },
    [],
  );

  useEffect(() => {
    if (auth.kind !== 'ready') return;
    (async () => {
      const loaded = await getMyProfile();
      if (!loaded) {
        router.replace('/create');
        return;
      }
      setProfile(loaded);
      applyRevision(await getLatestRevision(loaded.id));
    })().catch((caught) => {
      setError(caught instanceof Error ? caught.message : d.fallbackError);
      setProfile(null);
    });
  }, [auth.kind, router, d.fallbackError]);

  function applyRevision(latest: Revision | null): void {
    setRevision(latest);
    const document = latest?.source.files['profile.json'];
    if (document !== undefined) {
      setAuthoring('document');
      setDocumentText(pretty('profile.json', document));
    } else {
      setAuthoring('code');
      setFiles({
        'Profile.tsx': latest?.source.files['Profile.tsx'] ?? '',
        'styles.css': latest?.source.files['styles.css'] ?? '',
      });
    }
  }

  async function reload(): Promise<void> {
    if (!profile) return;
    setError('');
    setNotice('');
    applyRevision(await getLatestRevision(profile.id));
  }

  async function saveAndBuild(): Promise<void> {
    if (!profile) return;
    setBusy(true);
    setError('');
    setNotice('');
    setJob(null);
    setPreviewUrl(null);
    try {
      let next: Revision;
      if (authoring === 'document') {
        const parsed = parseDocument(documentText, d.invalidJson, d.invalidDocument);
        if (!parsed.success) {
          setError(parsed.error);
          return;
        }
        next = await createDocumentRevision(profile.id, parsed.value, revision?.id ?? null);
      } else {
        next = await createRevision(profile.id, files, revision?.id ?? null);
      }

      setRevision(next);
      let current = await startBuild(profile.id, next.id);
      setJob(current);
      for (
        let i = 0;
        i < POLL_LIMIT && (current.status === 'queued' || current.status === 'running');
        i++
      ) {
        await new Promise((resolve) => setTimeout(resolve, POLL_MS));
        if (cancelled.current) return;
        current = await getBuild(current.id);
        setJob(current);
      }

      if (current.status === 'succeeded' && current.artifactId) {
        setPreviewUrl((await createPreview(current.artifactId)).url);
        setNotice(d.succeeded);
        applyRevision(await getLatestRevision(profile.id));
      } else if (current.status !== 'queued' && current.status !== 'running') {
        setError(current.diagnostics[0]?.message ?? d.failed);
      }
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : d.fallbackError);
    } finally {
      setBusy(false);
    }
  }

  async function copy(name: string, value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      setCopied(name);
      window.setTimeout(() => setCopied(''), 1500);
    } catch {
      setCopied('');
    }
  }

  if (auth.kind === 'loading') return <Spinner />;
  if (auth.kind !== 'ready') return null;
  if (profile === undefined) return <Spinner />;
  if (profile === null) return <ErrorBanner message={error || d.fallbackError} />;

  const validation =
    authoring === 'document' ? parseDocument(documentText, d.invalidJson, d.invalidDocument) : null;
  const status = job ? d[job.status] : null;
  const diagnostics = job?.diagnostics ?? [];

  return (
    <Shell user={auth.user} wide>
      <div style={{ display: 'flex', flexDirection: 'column', gap: 20 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
          <div>
            <h2 style={{ fontSize: 26, fontWeight: 800 }}>{d.title}</h2>
            <p style={{ color: 'var(--text-muted)', fontSize: 13, marginTop: 4, maxWidth: 720 }}>
              {d.privateNote}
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
              <div
                style={{
                  display: 'flex',
                  justifyContent: 'space-between',
                  alignItems: 'center',
                  gap: 8,
                  marginBottom: 10,
                  flexWrap: 'wrap',
                }}
              >
                <div>
                  <h3 style={{ fontSize: 15, fontWeight: 700 }}>
                    {authoring === 'document' ? d.documentSource : d.source}
                  </h3>
                  <p style={{ color: 'var(--text-muted)', fontSize: 12, marginTop: 4 }}>
                    {authoring === 'document' ? d.documentHint : d.subtitle}
                  </p>
                </div>
                <button onClick={() => void reload()} style={ghostBtn}>
                  {d.reset}
                </button>
              </div>

              {authoring === 'document' ? (
                <>
                  <label htmlFor="profile-json" style={label}>
                    profile.json
                  </label>
                  <textarea
                    id="profile-json"
                    value={documentText}
                    onChange={(event) => setDocumentText(event.target.value)}
                    rows={24}
                    spellCheck={false}
                    style={codeEditor}
                  />
                  <p
                    role="status"
                    style={{
                      color: validation?.success ? 'var(--text-muted)' : 'var(--error-text)',
                      fontSize: 12,
                      marginTop: 8,
                      whiteSpace: 'pre-wrap',
                    }}
                  >
                    {validation?.success ? d.validDocument : validation?.error}
                  </p>
                </>
              ) : (
                <>
                  <SourceEditor
                    id="profile-tsx"
                    title={d.source}
                    value={files['Profile.tsx']}
                    onChange={(value) => setFiles({ ...files, 'Profile.tsx': value })}
                  />
                  <SourceEditor
                    id="styles-css"
                    title={d.styles}
                    value={files['styles.css']}
                    onChange={(value) => setFiles({ ...files, 'styles.css': value })}
                  />
                </>
              )}

              <div
                style={{
                  display: 'flex',
                  gap: 8,
                  alignItems: 'center',
                  flexWrap: 'wrap',
                  marginTop: 12,
                }}
              >
                <button
                  onClick={() => void saveAndBuild()}
                  disabled={busy || (authoring === 'document' && !validation?.success)}
                  style={accentBtn}
                >
                  {busy ? d.saving : d.saveAndBuild}
                </button>
                {status && (
                  <p role="status" style={{ color: 'var(--text-muted)', fontSize: 13 }}>
                    {status}
                  </p>
                )}
              </div>
            </section>

            {error && <ErrorBanner message={error} />}
            {diagnostics.length > 0 && (
              <section style={panel}>
                <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 10 }}>{d.diagnostics}</h3>
                <ul style={{ display: 'flex', flexDirection: 'column', gap: 10, paddingLeft: 18 }}>
                  {diagnostics.map((item, index) => (
                    <li key={index} style={{ fontSize: 14, lineHeight: 1.5 }}>
                      <code style={{ fontSize: 12 }}>{item.path}</code> — {item.message}
                      {item.recommendation && (
                        <span style={{ display: 'block', color: 'var(--text-muted)' }}>
                          {item.recommendation}
                        </span>
                      )}
                    </li>
                  ))}
                </ul>
              </section>
            )}

            <section style={{ ...panel, padding: 0, overflow: 'hidden' }}>
              {previewUrl ? (
                <iframe
                  key={previewUrl}
                  src={previewUrl}
                  sandbox="allow-scripts allow-popups allow-popups-to-escape-sandbox"
                  title={d.preview}
                  style={{ width: '100%', height: 480, border: 'none', display: 'block' }}
                />
              ) : (
                <p style={{ padding: 24, color: 'var(--text-muted)', fontSize: 14 }}>
                  {d.previewEmpty}
                </p>
              )}
            </section>

            <section style={panel}>
              <h3 style={{ fontSize: 15, fontWeight: 700, marginBottom: 4 }}>{d.privateDetails}</h3>
              <p style={{ color: 'var(--text-muted)', fontSize: 12, marginBottom: 12 }}>
                {d.privateNote}
              </p>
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
                  <button onClick={() => void copy('profile.json', documentText)} style={ghostBtn}>
                    {copied === 'profile.json' ? d.copied : d.copy}
                  </button>
                ) : (
                  Object.entries(files).map(([name, value]) => (
                    <button key={name} onClick={() => void copy(name, value)} style={ghostBtn}>
                      {copied === name ? d.copied : `${d.copy} ${name}`}
                    </button>
                  ))
                )}
              </div>
            </section>
          </>
        )}

        {notice && (
          <p role="status" style={{ color: 'var(--text-muted)', fontSize: 14 }}>
            {notice}
          </p>
        )}
      </div>
    </Shell>
  );
}

function SourceEditor({
  id,
  title,
  value,
  onChange,
}: {
  id: string;
  title: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 6, marginTop: 12 }}>
      <label htmlFor={id} style={label}>
        {title}
      </label>
      <textarea
        id={id}
        value={value}
        rows={14}
        spellCheck={false}
        onChange={(event) => onChange(event.target.value)}
        style={codeEditor}
      />
    </div>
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

function parseDocument(
  text: string,
  invalidJson: string,
  invalidDocument: string,
): { success: true; value: unknown } | { success: false; error: string } {
  let value: unknown;
  try {
    value = JSON.parse(text) as unknown;
  } catch {
    return { success: false, error: invalidJson };
  }
  const parsed = documentSchema.safeParse(value);
  if (parsed.success) return { success: true, value: parsed.data };
  const issues = parsed.error.issues
    .slice(0, 8)
    .map((issue) => `${issue.path.join('.') || 'document'}: ${issue.message}`);
  return {
    success: false,
    error: [invalidDocument, ...issues].join('\n'),
  };
}

const panel: CSSProperties = {
  background: 'var(--surface)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-card)',
  padding: '20px 22px',
  boxShadow: 'var(--shadow-soft)',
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

const codeEditor: CSSProperties = {
  width: '100%',
  fontFamily: 'var(--font-mono)',
  fontSize: 13,
  lineHeight: 1.55,
  padding: 14,
  background: 'var(--surface-2)',
  color: 'var(--text)',
  border: '1px solid var(--border)',
  borderRadius: 'var(--radius-control)',
  resize: 'vertical',
  tabSize: 2,
};
